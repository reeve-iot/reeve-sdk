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

fn switch(on: bool) -> Value {
    json!({ "key": "switch.channels[0].isOn", "kind": "Toggle", "boolValue": on })
}

fn command(values: &[Value]) -> InputCommandRequest {
    let command = json!({ "deviceType": "Switch", "values": values });
    serde_json::from_value(json!({ "sourceId": "lamp", "command": command })).unwrap()
}

#[test]
fn the_lamp_is_found_and_switched() {
    let harness = Harness::new(super::lamp());
    harness.open_network("");
    let instance = harness.create(json!({ "address": device() }));
    instance.start().unwrap();
    let switched = |values: &[Value]| instance.call::<_, ()>("input.command", &command(values));
    switched(&[switch(true)]).unwrap();
    let dimmed = json!({ "key": "light.brightness", "kind": "Number", "numberValue": 40 });
    let other = json!({ "key": "switch.channels[1].isOn", "kind": "Toggle", "boolValue": false });
    let without_value = json!({ "key": "switch.channels[0].isOn", "kind": "Toggle" });
    for refused in [vec![], vec![without_value], vec![other], vec![switch(false), dimmed]] {
        assert_eq!(switched(&refused).unwrap_err().code(), Some("NOT_SUPPORTED"));
    }
    instance.call::<_, ()>("input.resync", &()).unwrap();
    assert_eq!(harness.asked::<DeviceDiscoveredRequest>("device.discovered").len(), 2);
    let states = harness.asked::<DeviceStateRequest>("device.state");
    let states = serde_json::to_value(states).unwrap();
    let is_on: Vec<&Value> = (0..3).map(|at| &states[at]["state"]["channels"][0]["isOn"]).collect();
    assert_eq!(is_on, [false, true, true]);
    instance.stop().unwrap();
}
