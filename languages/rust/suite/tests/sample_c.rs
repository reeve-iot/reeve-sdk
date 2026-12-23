//! The sample in C, driven by the same harness as a plugin in Rust.

use std::ffi::{c_char, c_int};
use std::sync::mpsc::channel;
use std::sync::{Arc, Mutex};
use std::time::Duration;

use reeve_plugin::harness::Harness;
use reeve_plugin::{Error, Level};
use serde_json::{Value, json};
use suite as _;

unsafe extern "C" {
    fn sample_main(argc: c_int, argv: *mut *mut c_char) -> c_int;
}

fn sample() -> Harness {
    Harness::main(|| {
        assert_eq!(unsafe { sample_main(0, std::ptr::null_mut()) }, 0);
    })
}

fn switch(on: Value) -> Value {
    json!({
        "sourceId": "lamp",
        "command": {
            "deviceType": "Switch",
            "values": [{ "key": "switch.channels[0].isOn", "kind": "Toggle", "boolValue": on }],
        },
    })
}

fn is_on(state: &Value) -> bool {
    state["state"]["channels"][0]["isOn"] == true
}

#[test]
fn the_lamp_is_reported_and_switched() {
    let harness = sample();
    let instance = harness.create(json!({ "name": "Desk" }));
    instance.start().unwrap();
    let devices = harness.asked::<Value>("device.discovered");
    assert_eq!(devices[0]["device"]["friendlyName"], "Desk");
    instance.call::<_, ()>("input.command", &switch(json!(true))).unwrap();
    instance.call::<_, ()>("input.resync", &()).unwrap();
    instance.call::<_, ()>("input.command", &switch(json!(false))).unwrap();
    let states: Vec<bool> = harness.asked("device.state").iter().map(is_on).collect();
    assert_eq!(states, [false, true, true, false]);
    assert_eq!(harness.log(), [(Level::Info, String::from("The lamp is there."))]);
    instance.stop().unwrap();
}

#[test]
fn a_command_it_does_not_know_is_refused() {
    let harness = sample();
    let instance = harness.create(json!({}));
    let error = instance
        .call::<_, ()>("input.command", &switch(Value::Null))
        .unwrap_err();
    assert_eq!(error.code(), Some("NOT_SUPPORTED"));
}

#[test]
fn a_command_it_knows_only_in_part_changes_nothing() {
    let harness = sample();
    let instance = harness.create(json!({}));
    let mut command = switch(json!(true));
    let dimmed = json!({ "key": "light.brightness", "kind": "Number", "numberValue": 40 });
    command["command"]["values"].as_array_mut().unwrap().push(dimmed);
    let error = instance.call::<_, ()>("input.command", &command).unwrap_err();
    assert_eq!(error.code(), Some("NOT_SUPPORTED"));
    instance.call::<_, ()>("input.resync", &()).unwrap();
    let states: Vec<bool> = harness.asked("device.state").iter().map(is_on).collect();
    assert_eq!(states, [false]);
}

#[test]
fn the_host_ends_with_the_state_of_the_last_command() {
    let harness = sample();
    let instance = harness.create(json!({}));
    let (on_arrived, on_arrival) = channel();
    let (off_taken, off_was_taken) = channel();
    let off_was_taken = Mutex::new(off_was_taken);
    let taken = Arc::new(Mutex::new(Vec::new()));
    let host = Arc::clone(&taken);
    harness.answer("device.state", move |state: Value| {
        if is_on(&state) {
            on_arrived.send(()).unwrap();
            let _ = off_was_taken.lock().unwrap().recv_timeout(Duration::from_millis(200));
            host.lock().unwrap().push(true);
        } else {
            host.lock().unwrap().push(false);
            off_taken.send(()).unwrap();
        }
        Ok(())
    });
    let on = instance.begin::<_, ()>("input.command", &switch(json!(true)));
    on_arrival.recv_timeout(Duration::from_secs(10)).unwrap();
    let off = instance.begin::<_, ()>("input.command", &switch(json!(false)));
    on.wait().unwrap();
    off.wait().unwrap();
    assert_eq!(*taken.lock().unwrap(), [true, false]);
}

#[test]
fn a_failure_of_the_host_is_passed_on() {
    let harness = sample();
    harness.answer("device.discovered", |_: Value| -> reeve_plugin::Result<()> {
        Err(Error::coded("PERMISSION_DENIED", "devices are not allowed"))
    });
    let error = harness.create(json!({})).start().unwrap_err();
    assert_eq!(error, Error::coded("PERMISSION_DENIED", "devices are not allowed"));
}

#[test]
fn the_block_converts_and_refuses() {
    let harness = sample();
    let run = |mired: i32| {
        let request = json!({ "blockTypeId": "sample-native-c.kelvin", "inputs": { "Mired": mired } });
        harness.call::<_, Value>("block.execute", &request)
    };
    assert_eq!(run(250).unwrap(), json!({ "outputs": { "Kelvin": 4000 } }));
    let details = run(0).unwrap_err().details().cloned().unwrap();
    assert_eq!(
        details,
        json!({ "kind": "Coded", "workflowCode": "NOT_A_COLOR_TEMPERATURE" })
    );
}
