use std::ffi::{c_char, c_void, CStr, CString};
use std::net::{TcpListener, TcpStream};
use std::ptr;
use std::sync::atomic::{AtomicI32, AtomicPtr, Ordering};
use std::sync::mpsc::{self, Receiver, Sender};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;

use reeve_native_sys::*;
use serde_json::{json, Value};
use tungstenite::handshake::server::{Request, Response};
use tungstenite::{Message, WebSocket};

const INSTANCE_ID: &str = "6f1d3c2a-8b4e-4f7a-9c1d-2e3f4a5b6c7d";
const CORRELATION_ID: &str = "0b5e8a52-3c41-4d0f-9a8e-6f2c1d7b4e90";
const SNAPSHOT: &CStr = c"{\"devices\":[{\"externalId\":\"lamp-1\",\"vendor\":\"acme\"}],\"states\":[{\"externalId\":\"lamp-1\",\"telemetry\":{\"on\":true}}]}";
const RESPONSE: &CStr = c"{\"success\":true,\"payloadJson\":\"{\\\"level\\\":80}\"}";

struct Plugin {
    session: AtomicPtr<reeve_session>,
    events: Mutex<Sender<i32>>,
    stop_from_callback: AtomicI32,
    second_answer: AtomicI32,
    commands: Mutex<Vec<String>>,
}

unsafe extern "C" fn build_snapshot(_: *mut c_void, reply: *mut reeve_reply) {
    reeve_reply_snapshot(reply, SNAPSHOT.as_ptr());
}

unsafe extern "C" fn handle_command(user_data: *mut c_void, command_json: *const c_char, command: *mut reeve_command) {
    let plugin = &*(user_data as *const Plugin);
    let text = CStr::from_ptr(command_json).to_string_lossy().into_owned();
    plugin.commands.lock().unwrap().push(text);
    reeve_command_respond(command, RESPONSE.as_ptr());
    plugin.second_answer.store(reeve_command_respond(command, RESPONSE.as_ptr()), Ordering::SeqCst);
}

unsafe extern "C" fn on_event(user_data: *mut c_void, event: i32, _: *const c_char) {
    let plugin = &*(user_data as *const Plugin);
    if event == REEVE_EVENT_SESSION_ESTABLISHED {
        let status = reeve_session_stop(plugin.session.load(Ordering::SeqCst));
        plugin.stop_from_callback.store(status, Ordering::SeqCst);
    }
    let _ = plugin.events.lock().unwrap().send(event);
}

struct Recorded {
    authorization: Option<String>,
    hello: Value,
    snapshot: Value,
    command_response: Value,
    state: Value,
    private_data: Value,
    closed_by_client: bool,
}

fn frame(ws: &mut WebSocket<TcpStream>) -> Option<Value> {
    loop {
        match ws.read() {
            Ok(Message::Text(text)) => return Some(serde_json::from_str(text.as_str()).unwrap()),
            Ok(Message::Close(_)) | Err(_) => return None,
            Ok(_) => continue,
        }
    }
}

fn send(ws: &mut WebSocket<TcpStream>, value: Value) {
    ws.send(Message::text(value.to_string())).unwrap();
}

fn run_gateway(listener: TcpListener, ready: Sender<()>, collected: Sender<()>) -> Recorded {
    let (stream, _) = listener.accept().unwrap();
    stream.set_read_timeout(Some(Duration::from_secs(60))).unwrap();
    let authorization = Arc::new(Mutex::new(None));
    let seen = authorization.clone();
    let mut ws = tungstenite::accept_hdr(stream, move |request: &Request, response: Response| {
        *seen.lock().unwrap() = request
            .headers()
            .get("authorization")
            .map(|value| value.to_str().unwrap().to_owned());
        Ok(response)
    })
    .unwrap();

    let hello = frame(&mut ws).unwrap();
    send(
        &mut ws,
        json!({"messageId": "gw-1", "type": "helloAck", "payload": {"protocol": {"version": "1", "minSupported": "1"}, "heartbeatSeconds": 60}}),
    );
    let snapshot = frame(&mut ws).unwrap();
    send(
        &mut ws,
        json!({"messageId": "gw-2", "type": "command", "payload": {"commandKind": "set_level", "correlationId": CORRELATION_ID, "payloadJson": "{\"level\":80}"}}),
    );
    ready.send(()).unwrap();

    let (mut command_response, mut state, mut private_data) = (Value::Null, Value::Null, Value::Null);
    while command_response.is_null() || state.is_null() || private_data.is_null() {
        let next = frame(&mut ws).expect("the client must not close before every frame arrived");
        match (next["type"].as_str(), next["dataKind"].as_str()) {
            (Some("commandResponse"), _) => command_response = next,
            (Some("data"), Some("state")) => state = next,
            (Some("data"), Some("acme.scan")) => private_data = next,
            _ => {}
        }
    }

    collected.send(()).unwrap();
    let closed_by_client = frame(&mut ws).is_none();
    let authorization = authorization.lock().unwrap().clone();
    Recorded { authorization, hello, snapshot, command_response, state, private_data, closed_by_client }
}

fn wait_for(events: &Receiver<i32>, wanted: i32) {
    loop {
        let event = events.recv_timeout(Duration::from_secs(60)).expect("the session must raise the event");
        if event == wanted {
            return;
        }
    }
}

#[test]
fn a_plugin_written_in_rust_serves_a_gateway_session_through_libreeve() {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let url = CString::new(format!("ws://{}/ws/workloads/{INSTANCE_ID}", listener.local_addr().unwrap())).unwrap();
    let (ready_tx, ready_rx) = mpsc::channel();
    let (collected_tx, collected_rx) = mpsc::channel();
    let gateway = thread::spawn(move || run_gateway(listener, ready_tx, collected_tx));

    let (events_tx, events_rx) = mpsc::channel();
    let plugin = Box::new(Plugin {
        session: AtomicPtr::new(ptr::null_mut()),
        events: Mutex::new(events_tx),
        stop_from_callback: AtomicI32::new(i32::MIN),
        second_answer: AtomicI32::new(i32::MIN),
        commands: Mutex::new(Vec::new()),
    });
    let instance = CString::new(INSTANCE_ID).unwrap();
    let config = reeve_session_config {
        struct_size: std::mem::size_of::<reeve_session_config>() as u32,
        gateway_url: url.as_ptr(),
        workload_token: c"rwt_secret".as_ptr(),
        instance_id: instance.as_ptr(),
        app_version: c"2.3.0".as_ptr(),
        spec_hash: c"sha256:abc".as_ptr(),
        api_schema: ptr::null(),
    };
    let callbacks = reeve_session_callbacks {
        struct_size: std::mem::size_of::<reeve_session_callbacks>() as u32,
        user_data: &*plugin as *const Plugin as *mut c_void,
        build_snapshot: Some(build_snapshot),
        handle_command: Some(handle_command),
        on_event: Some(on_event),
    };

    let mut session = ptr::null_mut();
    unsafe {
        assert_eq!(reeve_session_create(&config, &callbacks, &mut session), REEVE_OK);
        plugin.session.store(session, Ordering::SeqCst);
        assert_eq!(reeve_session_start(session), REEVE_OK);
    }

    wait_for(&events_rx, REEVE_EVENT_SNAPSHOT_SENT);
    ready_rx.recv_timeout(Duration::from_secs(60)).unwrap();
    unsafe {
        assert_eq!(
            reeve_session_publish_state(session, c"{\"externalId\":\"lamp-1\",\"telemetry\":{\"on\":false,\"level\":80}}".as_ptr()),
            REEVE_OK
        );
        assert_eq!(
            reeve_session_publish_data(session, c"acme.scan".as_ptr(), c"{\"round\":7}".as_ptr()),
            REEVE_OK
        );
    }

    collected_rx.recv_timeout(Duration::from_secs(60)).unwrap();
    unsafe { assert_eq!(reeve_session_stop(session), REEVE_OK) };
    let recorded = gateway.join().unwrap();

    assert_eq!(recorded.authorization.as_deref(), Some("Bearer rwt_secret"));
    assert_eq!(recorded.hello["type"], "hello");
    assert_eq!(recorded.hello["payload"]["instanceId"], INSTANCE_ID);
    assert_eq!(recorded.hello["payload"]["appVersion"], "2.3.0");
    assert_eq!(recorded.hello["payload"]["specHash"], "sha256:abc");
    assert_eq!(recorded.snapshot["type"], "snapshot");
    assert_eq!(recorded.snapshot["payload"]["devices"][0]["externalId"], "lamp-1");
    assert_eq!(recorded.snapshot["payload"]["states"][0]["telemetry"]["on"], true);
    assert_eq!(recorded.command_response["payload"]["correlationId"], CORRELATION_ID);
    assert_eq!(recorded.command_response["payload"]["success"], true);
    assert_eq!(recorded.command_response["payload"]["payloadJson"], "{\"level\":80}");
    assert_eq!(recorded.state["payload"]["telemetry"]["level"], 80);
    assert_eq!(recorded.private_data["payload"]["round"], 7);
    assert!(recorded.closed_by_client, "stopping the session closes the socket");

    let commands = plugin.commands.lock().unwrap().clone();
    assert_eq!(commands.len(), 1);
    let command: Value = serde_json::from_str(&commands[0]).unwrap();
    assert_eq!(command["commandKind"], "set_level");
    assert_eq!(command["correlationId"], CORRELATION_ID);
    assert_eq!(plugin.second_answer.load(Ordering::SeqCst), REEVE_ERROR_INVALID_HANDLE);
    assert_eq!(plugin.stop_from_callback.load(Ordering::SeqCst), REEVE_ERROR_REENTRANT_CALL);

    unsafe { assert_eq!(reeve_session_free(session), REEVE_OK) };
    drop(events_rx);
    drop(plugin);
}
