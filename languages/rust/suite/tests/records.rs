//! The records against the examples of the contract.

use reeve_plugin::jiff::Timestamp;
use reeve_plugin::records::*;
use serde::Serialize;
use serde::de::DeserializeOwned;
use serde_json::Value;

fn check<T: DeserializeOwned + Serialize>(record: &str, example: &str) {
    let expected: Value = serde_json::from_str(example).unwrap();
    let read: T = serde_json::from_str(example).unwrap_or_else(|error| panic!("{record}: {error}"));
    let written = serde_json::to_value(read).unwrap();
    assert!(same(&expected, &written), "{record}:\n{expected:#}\n{written:#}");
}

fn same(left: &Value, right: &Value) -> bool {
    match (left, right) {
        (Value::Object(left), Value::Object(right)) => {
            left.len() == right.len()
                && left
                    .iter()
                    .all(|(name, value)| right.get(name).is_some_and(|other| same(value, other)))
        }
        (Value::Array(left), Value::Array(right)) => {
            left.len() == right.len() && left.iter().zip(right).all(|(left, right)| same(left, right))
        }
        (Value::Number(left), Value::Number(right)) => left.as_f64() == right.as_f64(),
        (Value::String(left), Value::String(right)) => {
            left == right || matches!((time(left), time(right)), (Some(left), Some(right)) if left == right)
        }
        _ => left == right,
    }
}

fn time(text: &str) -> Option<Timestamp> {
    text.parse().ok()
}

macro_rules! round_trips {
    ($(($record:ident, $path:literal),)*) => {
        #[test]
        fn every_example_survives_reading_and_writing() {
            $(check::<$record>(stringify!($record), include_str!($path));)*
        }
    };
}

include!(concat!(env!("OUT_DIR"), "/examples.rs"));

#[test]
fn a_union_names_its_record() {
    let device = SwitchDevice::new([SwitchChannel::new(1, true)], "lamp", "Lamp", true);
    let json = serde_json::to_value(CanonicalDevice::from(device.clone())).unwrap();
    assert_eq!(json["type"], "Switch");
    assert_eq!(serde_json::from_value::<CanonicalDevice>(json).unwrap(), device.into());
}

#[test]
fn secrets_are_not_shown() {
    let proxy = EgressProxyResponse::new("proxy", 1080, "plugin", "hunter2", 1000, 1_000_000);
    let shown = format!("{proxy:?}");
    assert!(shown.contains("proxy") && !shown.contains("hunter2"), "{shown}");
    let answers = ConfigFlowSubmitRequest::new(
        "flow",
        Default::default(),
        "login",
        [("password", "hunter2")],
        [("before", [(String::from("token"), "hunter2".into())].into())],
    );
    assert!(!format!("{answers:?}").contains("hunter2"));
}
