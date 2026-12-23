use serde::Serialize;
use serde::de::DeserializeOwned;

use crate::{Error, Result};

pub(crate) fn write<T: Serialize + ?Sized>(what: &str, value: &T) -> Result<String> {
    let json =
        serde_json::to_string(value).map_err(|error| Error::new(format!("{what} cannot be written: {error}")))?;
    Ok(if json == "null" { String::from("{}") } else { json })
}

pub(crate) fn read<T: DeserializeOwned>(what: &str, json: &str) -> Result<T> {
    let mut reader = serde_json::Deserializer::from_str(json);
    serde_path_to_error::deserialize(&mut reader).map_err(|error| {
        let path = error.path().to_string();
        unreadable(what, &path, &error.into_inner().to_string())
    })
}

pub(crate) fn convert<T: DeserializeOwned>(what: &str, value: &impl Serialize) -> Result<T> {
    read_message(what, &serde_json::to_string(value)?)
}

pub(crate) fn unreadable(what: &str, path: &str, reason: &str) -> Error {
    let place = if path == "." {
        String::new()
    } else {
        format!(" at '{path}'")
    };
    Error::new(format!("{what} cannot be read{place}: {}", without_values(reason)))
}

fn without_values(reason: &str) -> &str {
    if reason.starts_with("missing field") {
        return reason;
    }
    match reason.rfind(", expected ") {
        Some(at) => &reason[at + 2..],
        None => "it has the wrong form",
    }
}

pub(crate) fn write_request<T: Serialize + ?Sized>(operation: &str, value: &T) -> Result<String> {
    write(&format!("the request of '{operation}'"), value)
}

pub(crate) fn write_response<T: Serialize + ?Sized>(operation: &str, value: &T) -> Result<String> {
    write(&format!("the response of '{operation}'"), value)
}

pub(crate) fn request<T: DeserializeOwned>(operation: &str, json: &str) -> Result<T> {
    read_message(&format!("the request of '{operation}'"), json)
}

pub(crate) fn response<T: DeserializeOwned>(operation: &str, json: &str) -> Result<T> {
    read_message(&format!("the response of '{operation}'"), json)
}

fn read_message<T: DeserializeOwned>(what: &str, json: &str) -> Result<T> {
    if matches!(json, "" | "{}") {
        read(what, "{}").or_else(|error| serde_json::from_str("null").map_err(|_| error))
    } else {
        read(what, json)
    }
}

pub(crate) fn error(json: &str) -> Error {
    serde_json::from_str(json).unwrap_or_else(|_| Error::new("the host gave no reason"))
}
