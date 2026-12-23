use std::io::{BufRead, BufReader, Read, Write};
use std::net::{TcpListener, TcpStream};

use reeve_plugin::harness::Harness;
use reeve_plugin::records::{DeviceDiscoveredRequest, DeviceStateRequest, InputCommandRequest};
use serde_json::{Value, json};

fn exchange(client: TcpStream, power: &mut String) -> std::io::Result<()> {
    let mut client = BufReader::new(client);
    let (mut line, mut length) = (String::new(), 0);
    while client.read_line(&mut line)? > 2 {
        if let Some(value) = line.to_ascii_lowercase().strip_prefix("content-length:") {
            length = value.trim().parse().unwrap_or(0);
        }
        line.clear();
    }
    if length > 0 {
        let mut body = vec![0; length];
        client.read_exact(&mut body)?;
        *power = String::from_utf8_lossy(&body).into_owned();
    }
    let head = format!(
        "HTTP/1.1 200 OK\r\nContent-Length: {}\r\nConnection: close",
        power.len()
    );
    write!(client.get_mut(), "{head}\r\n\r\n{power}")
}

fn device() -> String {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let address = listener.local_addr().unwrap().to_string();
    std::thread::spawn(move || {
        let mut power = String::from("off");
        for client in listener.incoming().flatten() {
            let _ = exchange(client, &mut power);
        }
    });
    address
}

fn command(value: Value) -> InputCommandRequest {
    let value = json!({ "key": "switch.channels[0].isOn", "kind": "Toggle", "boolValue": value });
    let command = json!({ "deviceType": "Switch", "values": [value] });
    serde_json::from_value(json!({ "sourceId": "lamp", "command": command })).unwrap()
}

#[test]
fn the_lamp_is_found_and_switched() {
    let harness = Harness::new(super::lamp());
    harness.open_network("");
    let instance = harness.create(json!({ "address": device() }));
    instance.start().unwrap();
    instance.call::<_, ()>("input.command", &command(json!(true))).unwrap();
    let refused = instance
        .call::<_, ()>("input.command", &command(Value::Null))
        .unwrap_err();
    assert_eq!(refused.code(), Some("NOT_SUPPORTED"));
    assert_eq!(harness.asked::<DeviceDiscoveredRequest>("device.discovered").len(), 1);
    let states = harness.asked::<DeviceStateRequest>("device.state");
    let states = serde_json::to_value(states).unwrap();
    assert_eq!(states[0]["state"]["channels"][0]["isOn"], false);
    assert_eq!(states[1]["state"]["channels"][0]["isOn"], true);
    instance.stop().unwrap();
}
