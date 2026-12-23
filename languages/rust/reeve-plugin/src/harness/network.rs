use std::io::{Error, Read, Result, Write};
use std::net::{Ipv4Addr, Ipv6Addr, Shutdown, TcpListener, TcpStream};
use std::thread;

use super::Harness;
use crate::records::{EgressProxyResponse, TlsTrustResponse};

const USERNAME: &str = "plugin";
const PASSWORD: &str = "harness";

impl Harness {
    /// Lets the plugin reach the network, as a host does that granted every address: `egress.proxy` names a proxy of the
    /// harness, and `tls.trust` lists the certificates in `certificates_pem`, which may be empty.
    ///
    /// # Panics
    ///
    /// When no port of this machine is free.
    pub fn open_network(&self, certificates_pem: &str) {
        let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).expect("no port is free");
        let port = listener.local_addr().expect("the proxy has no address").port();
        thread::spawn(move || {
            for client in listener.incoming().flatten() {
                thread::spawn(move || serve(client));
            }
        });
        let proxy = EgressProxyResponse::new("127.0.0.1", port.into(), USERNAME, PASSWORD, 10_000, 10_000_000);
        self.answer("egress.proxy", move |()| Ok(proxy.clone()));
        let trust = TlsTrustResponse::new(certificates_pem);
        self.answer("tls.trust", move |()| Ok(trust.clone()));
    }
}

fn read<const N: usize>(stream: &mut TcpStream) -> Result<[u8; N]> {
    let mut bytes = [0; N];
    stream.read_exact(&mut bytes)?;
    Ok(bytes)
}

fn read_text(stream: &mut TcpStream) -> Result<String> {
    let [length] = read(stream)?;
    let mut text = vec![0; length.into()];
    stream.read_exact(&mut text)?;
    String::from_utf8(text).map_err(Error::other)
}

fn serve(mut client: TcpStream) -> Result<()> {
    let [_, methods] = read(&mut client)?;
    std::io::copy(&mut (&client).take(methods.into()), &mut std::io::sink())?;
    client.write_all(&[5, 2])?;
    let [_] = read(&mut client)?;
    let known = read_text(&mut client)? == USERNAME && read_text(&mut client)? == PASSWORD;
    client.write_all(&[1, u8::from(!known)])?;
    if !known {
        return Ok(());
    }
    let [_, _, _, kind] = read(&mut client)?;
    let host = match kind {
        1 => Ipv4Addr::from(read(&mut client)?).to_string(),
        4 => Ipv6Addr::from(read::<16>(&mut client)?).to_string(),
        _ => read_text(&mut client)?,
    };
    let port = u16::from_be_bytes(read(&mut client)?);
    let server = TcpStream::connect((host, port));
    client.write_all(&[5, if server.is_ok() { 0 } else { 5 }, 0, 1, 0, 0, 0, 0, 0, 0])?;
    let server = server?;
    let (from_client, to_server) = (client.try_clone()?, server.try_clone()?);
    thread::spawn(move || pass(from_client, to_server));
    pass(server, client)
}

fn pass(mut from: TcpStream, mut to: TcpStream) -> Result<()> {
    std::io::copy(&mut from, &mut to)?;
    to.shutdown(Shutdown::Write)
}
