//! The sample in C, driven by the same harness as a plugin in Rust.

use std::ffi::{c_char, c_int};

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
    assert_eq!(details["workflowCode"], "NOT_A_COLOR_TEMPERATURE");
}
