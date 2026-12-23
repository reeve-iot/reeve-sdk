//! What the harness refuses, as the library does it.

use std::ffi::{CStr, c_char, c_void};
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::ptr::{null, null_mut};
use std::sync::mpsc::channel;
use std::time::Duration;

use ::reeve_plugin::harness::Harness;
use ::reeve_plugin::records::*;
use ::reeve_plugin::sys::*;
use ::reeve_plugin::{CallHost, Error, Host, Level, Plugin, PluginType, Result, codes, plugin};
use serde_json::{Value, json};

fn refusal<T: std::fmt::Debug>(start: impl FnOnce() -> T) -> String {
    let panic = catch_unwind(AssertUnwindSafe(start)).unwrap_err();
    let text = panic.downcast_ref::<&str>().map(|text| String::from(*text));
    text.or_else(|| panic.downcast_ref::<String>().cloned()).unwrap()
}

fn answering(operations: &[&str]) -> PluginType<()> {
    let add = |plugin: PluginType<()>, name: &&str| plugin.on_type(name, |_, (): ()| Ok(()));
    operations.iter().fold(plugin("refused"), add)
}

fn repairing() -> PluginType<()> {
    plugin("repairing").repair_flow(
        "sign-in",
        |_, host, _| {
            host.device_removed(&DeviceRemovedRequest::new("lamp"))?;
            Ok(ConfigFlowStep::validate("again", "Again"))
        },
        |_, host, _| {
            host.device_removed(&DeviceRemovedRequest::new("lamp"))?;
            Ok(FlowSubmitResponse::finish())
        },
    )
}

#[test]
fn a_plugin_that_lacks_a_part_does_not_run() {
    let cases: [(&[&str], &str); 9] = [
        (&["lamp.dance"], "'lamp.dance'"),
        (&["devices.list"], "'devices.list'"),
        (
            &["camera.session_open", "camera.session_signal"],
            "'camera.session_close'",
        ),
        (&["drain.restore"], "'drain.capture'"),
        (&["notification.send"], "'notification.test'"),
        (&["action_flow.start", "action_flow.submit"], "'menu.get'"),
        (&["repair_flow.start", "repair_flow.submit"], "'repairFlowIds'"),
        (&["discovery.scan"], "'discoveryProviderType'"),
        (&["onboarding.context", "onboarding.complete"], "'onboardingKind'"),
    ];
    for (operations, missing) in cases {
        let refusal = refusal(|| Harness::new(answering(operations)));
        assert!(refusal.contains(missing), "{refusal}");
    }
    let nameless = refusal(|| Harness::new(plugin::<()>("a").discovery("", |_, _| Ok(DiscoveryScanResponse::new([])))));
    assert!(nameless.contains("'discoveryProviderType'"), "{nameless}");
    Harness::new(answering(&["action_flow.start", "action_flow.submit", "menu.get"]));
    Harness::new(repairing());
}

unsafe extern "C" fn create(
    user: *mut c_void,
    _: *mut reeve_host,
    _: *const c_char,
    instance: *mut *mut c_void,
) -> i32 {
    unsafe { *instance = user };
    REEVE_OK
}

unsafe extern "C" fn answer_twice(_: *mut c_void, reply: *mut reeve_reply) {
    unsafe {
        reeve_reply_ok(reply, null());
        reeve_reply_ok(reply, null());
    }
}

unsafe extern "C" fn destroy(_: *mut c_void) {}

unsafe extern "C" fn answer_without_json(
    _: *mut c_void,
    _: *mut c_void,
    host: *mut reeve_host,
    _: *const c_char,
    _: *const c_char,
    reply: *mut reeve_reply,
) {
    unsafe {
        reeve_reply_ok(reply, c"{".as_ptr());
        assert_eq!(reeve_cancelled(host, 0), REEVE_INVALID_STATE);
    }
}

fn raw(change: impl FnOnce(&mut reeve_plugin) + Send + 'static) -> Harness {
    Harness::main(move || {
        let mut plugin = reeve_plugin {
            struct_size: size_of::<reeve_plugin>() as u32,
            plugin_type_id: c"raw".as_ptr(),
            operations: null(),
            facts_json: null(),
            user: std::ptr::dangling_mut::<u8>().cast(),
            create: Some(create),
            start: Some(answer_twice),
            stop: Some(answer_twice),
            destroy: Some(destroy),
            call: Some(answer_without_json),
        };
        change(&mut plugin);
        unsafe { reeve_run(&plugin, 0, null_mut()) };
    })
}

#[test]
fn a_table_that_is_not_complete_does_not_run() {
    let size = refusal(|| raw(|plugin| plugin.struct_size = 8));
    assert!(size.contains("struct_size is 8"), "{size}");
    let callback = refusal(|| raw(|plugin| plugin.stop = None));
    assert!(callback.contains("is NULL"), "{callback}");
    let id = refusal(|| raw(|plugin| plugin.plugin_type_id = null()));
    assert!(id.contains("plugin_type_id is NULL"), "{id}");
    let facts = refusal(|| raw(|plugin| plugin.facts_json = c"{}}".as_ptr()));
    assert!(facts.contains(codes::INVALID_JSON), "{facts}");
    let nothing = refusal(|| {
        Harness::main(|| {
            unsafe { reeve_run(null(), 0, null_mut()) };
        })
    });
    assert!(nothing.contains("The plugin is NULL"), "{nothing}");
    assert!(raw(|_| ()).operations().is_empty());
}

#[test]
fn an_instance_is_not_null() {
    let harness = raw(|plugin| plugin.user = null_mut());
    let refusal = refusal(|| harness.create(json!({})));
    assert!(refusal.contains("no instance"), "{refusal}");
}

#[test]
fn a_second_answer_is_ignored_and_logged_once() {
    let harness = raw(|_| ());
    let instance = harness.create(json!({}));
    instance.start().unwrap();
    instance.stop().unwrap();
    let log = harness.log();
    assert_eq!(log.len(), 1, "{log:?}");
    assert_eq!(log[0].0, Level::Warning);
}

#[test]
fn an_answer_that_is_not_json_fails_and_ends_the_host_of_the_call() {
    let error = raw(|_| ()).call::<_, Value>("alert.deliver", &()).unwrap_err();
    assert_eq!(error.code(), Some(codes::INVALID_JSON));
}

fn code_of(error: Error) -> String {
    error.code().unwrap_or_default().to_owned()
}

#[test]
fn a_host_does_only_what_goes_with_its_kind() {
    let harness = Harness::new(
        plugin::<()>("asking")
            .on_type("alert.deliver", |host, operation: String| {
                host.call::<_, Value>(&operation, &())
            })
            .on_instance("health.get", |_, host, operation: String| {
                host.call::<_, Value>(&operation, &())
            })
            .block("asking.ask", |run, (): ()| {
                run.call::<_, Value>("script.home", &())?;
                run.health_report(&HealthReport::new(PluginHealthStatus::Healthy))
            }),
    );
    let of_type = |operation: &str| harness.call::<_, Value>("alert.deliver", operation).map_err(code_of);
    let instance = harness.create(json!({}));
    let of_instance = |operation: &str| instance.call::<_, Value>("health.get", operation).map_err(code_of);
    assert_eq!(of_type("devices.list"), Ok(json!({})));
    assert_eq!(of_type("issue.clear"), Ok(json!({})));
    assert_eq!(of_instance("device.removed"), Ok(json!({})));
    assert_eq!(of_type("device.removed").unwrap_err(), codes::WRONG_SCOPE);
    assert_eq!(of_type("health.report").unwrap_err(), codes::WRONG_SCOPE);
    assert_eq!(of_instance("script.home").unwrap_err(), codes::WRONG_SCOPE);
    assert_eq!(of_instance("lamp.dance").unwrap_err(), codes::OPERATION_UNKNOWN);
    assert_eq!(of_instance("input.command").unwrap_err(), codes::OPERATION_UNKNOWN);
    let run = json!({
        "blockTypeId": "asking.ask",
        "inputs": {},
        "executionId": "00000000-0000-0000-0000-000000000001",
        "userId": "00000000-0000-0000-0000-000000000002",
        "declaredOutputs": [],
        "hostTime": "2026-01-01T00:00:00Z",
    });
    let error = harness.call::<_, Value>("block.execute", &run).unwrap_err();
    assert_eq!(error.code(), Some(codes::WRONG_SCOPE), "{error}");
    assert_eq!(harness.asked::<Value>("script.home").len(), 1);
}

#[test]
fn the_start_and_the_end_of_a_flow_can_only_log() {
    let ask = |host: &CallHost<'_>| -> Result<Vec<String>> {
        host.info("in a flow");
        let operations = ["devices.list", "audit.write", "device.removed"];
        let ask = |operation| host.call::<_, Value>(operation, &()).unwrap_err();
        Ok(operations.into_iter().map(ask).map(code_of).collect())
    };
    let harness = Harness::new(
        plugin::<()>("flow")
            .on_type("config_flow.start", move |host, (): ()| ask(host))
            .on_type("config_flow.ended", move |host, (): ()| ask(host))
            .on_type("config_flow.submit", |host, (): ()| {
                host.call::<_, Value>("devices.list", &())
            }),
    );
    let expected = [codes::SERVICE_UNAVAILABLE, codes::INVALID_OPERATION, codes::WRONG_SCOPE];
    for operation in ["config_flow.start", "config_flow.ended"] {
        assert_eq!(harness.call::<_, Vec<String>>(operation, &()).unwrap(), expected);
    }
    assert_eq!(harness.log().len(), 2);
    harness.call::<_, Value>("config_flow.submit", &()).unwrap();
}

#[test]
fn a_repair_flow_reports_for_a_device_while_a_step_is_answered() {
    let harness = Harness::new(repairing());
    let start = RepairFlowStartRequest::new("sign-in");
    let error = harness.call::<_, Value>("repair_flow.start", &start).unwrap_err();
    assert_eq!(error.code(), Some(codes::INVALID_OPERATION));
    let instance = harness.create(json!({}));
    instance.call::<_, Value>("repair_flow.start", &start).unwrap();
    let submit = json!({
        "repairFlowId": "sign-in",
        "flowId": "flow",
        "userId": "00000000-0000-0000-0000-000000000001",
        "pluginInstanceId": "00000000-0000-0000-0000-000000000002",
        "issueId": "00000000-0000-0000-0000-000000000003",
        "stepId": "again",
        "answers": {},
        "priorStepAnswers": {},
    });
    harness.call::<_, Value>("repair_flow.submit", &submit).unwrap();
    assert_eq!(harness.asked::<Value>("device.removed").len(), 2);
}

struct Asking(Host);

impl Plugin for Asking {
    type Config = ();

    fn create(host: Host, (): ()) -> Result<Self> {
        Ok(Self(host))
    }
}

#[test]
fn a_call_that_was_given_up_cannot_ask_any_more() {
    let harness = Harness::new(
        plugin::<Asking>("asking").on_instance("health.get", |asking, host, (): ()| {
            assert!(host.wait_cancelled(Duration::from_secs(10)));
            let own = asking.0.devices_list().map(|_| ());
            Ok((host.devices_list().map_err(code_of).err(), own.map_err(code_of).err()))
        }),
    );
    harness.answer("devices.list", |()| Ok(json!({ "devices": [] })));
    let instance = harness.create(json!({ "address": "10.0.0.1" }));
    let running = instance.begin::<_, (Option<String>, Option<String>)>("health.get", &());
    running.cancel();
    assert_eq!(running.wait().unwrap(), (Some(codes::CANCELLED.to_owned()), None));
    assert_eq!(harness.asked::<()>("devices.list").len(), 1);
}

#[test]
fn an_ask_ends_when_its_call_is_given_up() {
    let harness = Harness::new(plugin::<()>("asking").on_type("alert.deliver", |host, (): ()| host.scenes_list()));
    let (asked, was_asked) = channel();
    let (give_up, given_up) = channel::<()>();
    let given_up = std::sync::Mutex::new(given_up);
    harness.answer("scenes.list", move |()| {
        asked.send(())?;
        given_up.lock().unwrap().recv()?;
        Ok(json!({ "scenes": [] }))
    });
    let running = harness.begin::<_, Value>("alert.deliver", &());
    was_asked.recv().unwrap();
    running.cancel();
    give_up.send(()).unwrap();
    assert_eq!(running.wait().unwrap_err().code(), Some(codes::CANCELLED));
}

#[test]
fn a_panic_in_the_answer_of_a_test_fails_the_ask() {
    let harness = Harness::new(plugin::<()>("asking").on_type("alert.deliver", |host, is_async: bool| {
        if is_async {
            futures::executor::block_on(host.scenes_list_async())
        } else {
            host.scenes_list()
        }
    }));
    harness.answer("scenes.list", |()| -> Result<()> { panic!("no scenes") });
    for is_async in [false, true] {
        let error = harness.call::<_, Value>("alert.deliver", &is_async).unwrap_err();
        assert_eq!(error.message(), "the answer of the test panicked: no scenes");
        assert_eq!(error.code(), Some(codes::FAILED));
    }
}

unsafe extern "C" fn ignore(_: *mut c_void, _: i32, _: *const c_char, _: *const c_char) {}

fn statuses(host: *mut reeve_host) -> Vec<(i32, i32)> {
    let list = c"devices.list".as_ptr();
    let call = |host, operation: *const c_char, request: Option<&CStr>| unsafe {
        reeve_call(host, operation, request.map_or(null(), CStr::as_ptr), null_mut())
    };
    let ended = std::ptr::without_provenance_mut(usize::MAX);
    unsafe {
        vec![
            (call(host, list, None), REEVE_OK),
            (call(null_mut(), list, None), REEVE_INVALID_ARGUMENT),
            (call(host, null(), None), REEVE_INVALID_ARGUMENT),
            (call(host, c"\xff".as_ptr(), None), REEVE_INVALID_ARGUMENT),
            (call(host, list, Some(c"\xff")), REEVE_INVALID_ARGUMENT),
            (call(host, list, Some(c"{")), REEVE_INVALID_JSON),
            (call(host, c"lamp.dance".as_ptr(), None), REEVE_FAILED),
            (call(ended, list, None), REEVE_INVALID_STATE),
            (reeve_cancelled(host, 0), 0),
            (reeve_cancelled(host, -1), REEVE_INVALID_ARGUMENT),
            (reeve_cancelled(ended, 0), REEVE_INVALID_STATE),
            (reeve_last_error(null_mut()), REEVE_INVALID_ARGUMENT),
            (
                reeve_call_async(host, list, null(), None, null_mut()),
                REEVE_INVALID_ARGUMENT,
            ),
            (
                reeve_call_async(ended, list, null(), Some(ignore), null_mut()),
                REEVE_INVALID_STATE,
            ),
            (reeve_run(null(), 0, null_mut()), REEVE_INVALID_STATE),
        ]
    }
}

#[test]
fn every_failure_has_the_status_of_the_header() {
    let harness = Harness::new(plugin::<()>("asking").on_type("alert.deliver", |host, (): ()| {
        unsafe { reeve_log(host.raw(), 6, c"no such level".as_ptr()) };
        Ok(statuses(host.raw()))
    }));
    for (at, (status, expected)) in harness
        .call::<_, Vec<(i32, i32)>>("alert.deliver", &())
        .unwrap()
        .into_iter()
        .enumerate()
    {
        assert_eq!(status, expected, "{at}");
    }
    assert!(harness.log().is_empty());
}
