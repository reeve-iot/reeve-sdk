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
    let harness = Harness::new(plugin::<()>("old").on_type("alert.deliver", |host, (): ()| {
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
    harness.call::<_, ()>("alert.deliver", &()).unwrap();
}

#[test]
fn a_value_it_does_not_know_is_not_sent_back() {
    let harness = Harness::new(plugin::<()>("old").on_instance("health.get", |_, host, (): ()| {
        let mut devices = host.devices_list()?.devices;
        let descriptor = devices.remove(1).availability_descriptor.unwrap();
        host.device_capabilities(&DeviceCapabilitiesRequest::new("copy", descriptor))
    }));
    harness.answer("devices.list", |()| Ok(devices()));
    let instance = harness.create(json!({}));
    let error = instance.call::<_, ()>("health.get", &()).unwrap_err();
    assert!(
        error.message().contains("the request of 'device.capabilities'"),
        "{error}"
    );
    assert!(error.message().contains("DeviceType::Unrecognized"), "{error}");
    assert!(harness.asked::<Value>("device.capabilities").is_empty());
}

#[test]
fn an_empty_request_or_answer_may_have_got_members() {
    let harness = Harness::new(plugin::<()>("old").health_get(|_, host| {
        host.issue_clear(&IssueClearRequest::new("OFFLINE"))?;
        Ok(HealthReport::new(PluginHealthStatus::Healthy))
    }));
    harness.answer("issue.clear", |_: Value| Ok(json!({ "cleared": true })));
    let instance = harness.create(json!({}));
    let health: Value = instance.call("health.get", &json!({ "detail": "full" })).unwrap();
    assert_eq!(health["status"], "Healthy");
    let error = instance.call::<_, Value>("health.get", &json!(["full"])).unwrap_err();
    assert!(error.message().contains("health.get"), "{error}");
}
