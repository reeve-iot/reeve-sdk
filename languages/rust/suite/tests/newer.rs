//! A plugin on a host that is newer than the crate.

use reeve_plugin::harness::Harness;
use reeve_plugin::records::*;
use reeve_plugin::{Error, plugin};
use serde_json::{Value, json};

const DEVICES: &str = include_str!("../../../../tests/Reeve.PluginNative.Tests/Examples/DeviceListResponse.json");

fn devices() -> Value {
    let mut answer: Value = serde_json::from_str(DEVICES).unwrap();
    let mut newer = answer["devices"][0].clone();
    newer["availabilityDescriptor"]["deviceType"] = json!("Teleporter");
    newer["availabilityDescriptor"]["capabilities"][0]["kind"] = json!("Place");
    newer["canonicalState"]["teleporter.target"] = json!({ "kind": "Place", "place": "Mars" });
    answer["devices"].as_array_mut().unwrap().push(newer);
    answer
}

#[test]
fn a_value_it_does_not_know_spoils_nothing_else() {
    let harness = Harness::new(plugin::<()>("old").on_type("test.look", |host, (): ()| {
        let devices = host.devices_list()?.devices;
        let [known, newer] = &devices[..] else {
            return Err(Error::new("not two devices"));
        };
        let known = known.availability_descriptor.as_ref().unwrap();
        assert_eq!(known.device_type, DeviceType::Light);
        assert_eq!(known.capabilities[0].kind, CapabilityKind::Number);
        let descriptor = newer.availability_descriptor.as_ref().unwrap();
        assert_eq!(descriptor.device_type, DeviceType::Unrecognized);
        assert_eq!(descriptor.capabilities[0].kind, CapabilityKind::Unrecognized);
        let state = newer.canonical_state.as_ref().unwrap();
        let kind = |key: &str| state[key].as_ref().unwrap().kind;
        assert_eq!(kind("light.isOn"), CapabilityKind::Toggle);
        assert_eq!(kind("teleporter.target"), CapabilityKind::Unrecognized);
        Ok(())
    }));
    harness.answer("devices.list", |()| Ok(devices()));
    harness.call::<_, ()>("test.look", &()).unwrap();
}

#[test]
fn a_value_it_does_not_know_is_not_sent_back() {
    let harness = Harness::new(plugin::<()>("old").on_type("test.copy", |host, (): ()| {
        let mut devices = host.devices_list()?.devices;
        let descriptor = devices.remove(1).availability_descriptor.unwrap();
        host.device_capabilities(&DeviceCapabilitiesRequest::new("copy", descriptor))
    }));
    harness.answer("devices.list", |()| Ok(devices()));
    let error = harness.call::<_, ()>("test.copy", &()).unwrap_err();
    assert!(
        error.message().contains("the request of 'device.capabilities'"),
        "{error}"
    );
    assert!(error.message().contains("DeviceType::Unrecognized"), "{error}");
    assert!(harness.asked::<Value>("device.capabilities").is_empty());
}
