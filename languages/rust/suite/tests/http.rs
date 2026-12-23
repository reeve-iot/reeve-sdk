//! The HTTP client on its way through the proxy to servers with different certificates.

use std::io::{BufRead, BufReader, Read, Write};
use std::net::{Ipv4Addr, TcpListener};
use std::sync::Arc;
use std::time::{Duration, Instant};

use rcgen::{BasicConstraints, CertificateParams, CertifiedIssuer, IsCa, KeyPair};
use reeve_plugin::harness::{Harness, Instance};
use reeve_plugin::records::*;
use reeve_plugin::ureq::Agent;
use reeve_plugin::{Error, Host, HttpOptions, Plugin, Result, plugin};
use rustls::crypto::aws_lc_rs::default_provider;
use rustls::pki_types::PrivatePkcs8KeyDer;
use rustls::{ServerConfig, ServerConnection, StreamOwned};
use serde::Deserialize;
use serde_json::json;

#[derive(Deserialize)]
struct Config {
    pin: Option<String>,
    timeout: Option<u64>,
}

struct Client(Agent);

impl Plugin for Client {
    type Config = Config;

    fn create(host: Host, config: Config) -> Result<Self> {
        let options = HttpOptions::new();
        let options = match config.pin {
            Some(pin) => options.pin("localhost", &pin),
            None => options,
        };
        let options = match config.timeout {
            Some(seconds) => options.timeout(Duration::from_secs(seconds)),
            None => options,
        };
        Ok(Self(host.http(&options)?))
    }
}

fn harness() -> Harness {
    Harness::new(
        plugin::<Client>("client").on_instance("http.request", |client, _, url: String| {
            Ok(client.0.get(url).call()?.body_mut().read_to_string()?)
        }),
    )
}

fn get(client: &Instance<'_>, url: &str) -> Result<String> {
    client.call("http.request", url)
}

fn answer(stream: impl Read + Write) -> std::io::Result<()> {
    let mut stream = BufReader::new(stream);
    let mut line = String::new();
    while stream.read_line(&mut line)? > 2 {
        line.clear();
    }
    let answer = b"HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\nhello";
    stream.get_mut().write_all(answer)?;
    stream.get_mut().flush()
}

fn serve(tls: Option<Arc<ServerConfig>>) -> u16 {
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).unwrap();
    let port = listener.local_addr().unwrap().port();
    std::thread::spawn(move || {
        for client in listener.incoming().flatten() {
            let _ = match &tls {
                Some(tls) => answer(StreamOwned::new(ServerConnection::new(tls.clone()).unwrap(), client)),
                None => answer(client),
            };
        }
    });
    port
}

fn server(certificate: &rcgen::Certificate, key: &KeyPair) -> String {
    let key = PrivatePkcs8KeyDer::from(key.serialize_der());
    let config = ServerConfig::builder_with_provider(Arc::new(default_provider()))
        .with_safe_default_protocol_versions()
        .unwrap()
        .with_no_client_auth()
        .with_single_cert(vec![certificate.der().clone()], key.into())
        .unwrap();
    format!("https://localhost:{}/", serve(Some(Arc::new(config))))
}

fn self_signed(name: &str) -> (rcgen::Certificate, KeyPair) {
    let key = KeyPair::generate().unwrap();
    let parameters = CertificateParams::new([String::from(name)]).unwrap();
    (parameters.self_signed(&key).unwrap(), key)
}

#[test]
fn a_request_goes_through_the_proxy() {
    let harness = harness();
    harness.open_network("");
    let url = format!("http://localhost:{}/", serve(None));
    assert_eq!(get(&harness.create(json!({})), &url).unwrap(), "hello");
    let refusing = EgressProxyResponse::new("127.0.0.1", 1, "a", "b", 1000, 1000);
    harness.answer("egress.proxy", move |()| Ok(refusing.clone()));
    get(&harness.create(json!({})), &url).unwrap_err();
}

#[test]
fn a_client_follows_the_proxy_to_its_new_address() {
    let harness = harness();
    harness.open_network("");
    let gone = EgressProxyResponse::new("127.0.0.1", 1, "a", "b", 1000, 1000);
    harness.answer("egress.proxy", move |()| Ok(gone.clone()));
    let client = harness.create(json!({}));
    let url = format!("http://localhost:{}/", serve(None));
    get(&client, &url).unwrap_err();
    harness.open_network("");
    assert_eq!(get(&client, &url).unwrap(), "hello");
    harness.answer("egress.proxy", |()| -> Result<()> {
        Err(Error::new("no proxy can be reached"))
    });
    assert_eq!(get(&client, &url).unwrap(), "hello");
}

#[test]
fn a_server_of_a_listed_authority_is_accepted_and_reported_once() {
    let mut authority = CertificateParams::new([]).unwrap();
    authority.is_ca = IsCa::Ca(BasicConstraints::Unconstrained);
    let authority = CertifiedIssuer::self_signed(authority, KeyPair::generate().unwrap()).unwrap();
    let key = KeyPair::generate().unwrap();
    let certificate = CertificateParams::new([String::from("localhost")]).unwrap();
    let url = server(&certificate.signed_by(&key, &authority).unwrap(), &key);
    let harness = harness();
    harness.open_network(&authority.pem());
    let client = harness.create(json!({}));
    assert_eq!(get(&client, &url).unwrap(), "hello");
    assert_eq!(get(&client, &url).unwrap(), "hello");
    let accepted = harness.asked::<TlsAcceptedRequest>("tls.accepted");
    assert_eq!(accepted.len(), 1);
    assert_eq!(accepted[0].host, "localhost");
}

#[test]
fn an_unknown_certificate_is_refused_and_reported() {
    let (certificate, key) = self_signed("localhost");
    let url = server(&certificate, &key);
    let harness = harness();
    harness.open_network("");
    get(&harness.create(json!({})), &url).unwrap_err();
    let refused = harness.asked::<TlsRejectedRequest>("tls.rejected");
    assert_eq!(refused.len(), 1);
    assert_eq!(refused[0].problems, [TlsProblem::ChainErrors]);
    assert!(refused[0].issuer.contains("rcgen"), "{refused:?}");
    let thumbprint = refused[0].thumbprint_sha256.clone().unwrap();
    let pinned = harness.create(json!({ "pin": thumbprint }));
    assert_eq!(get(&pinned, &url).unwrap(), "hello");
    let wrong = harness.create(json!({ "pin": thumbprint.replace(['0', '1', '2', '3'], "A") }));
    get(&wrong, &url).unwrap_err();
}

#[test]
fn a_listed_certificate_is_accepted_only_for_its_name() {
    let (certificate, key) = self_signed("localhost");
    let (other, other_key) = self_signed("lamp.local");
    let harness = harness();
    harness.open_network(&(certificate.pem() + &other.pem()));
    let client = harness.create(json!({}));
    assert_eq!(get(&client, &server(&certificate, &key)).unwrap(), "hello");
    get(&client, &server(&other, &other_key)).unwrap_err();
    let refused = harness.asked::<TlsRejectedRequest>("tls.rejected");
    assert_eq!(refused[0].problems, [TlsProblem::NameMismatch]);
}

fn take(client: &mut impl Read) -> std::io::Result<usize> {
    client.read(&mut [0; 512])
}

fn slow_proxy_to_a_silent_server(mut client: impl Read + Write) -> std::io::Result<()> {
    take(&mut client)?;
    std::thread::sleep(Duration::from_millis(1500));
    client.write_all(&[5, 0])?;
    take(&mut client)?;
    client.write_all(&[5, 0, 0, 1, 0, 0, 0, 0, 0, 0])?;
    while take(&mut client)? > 0 {}
    Ok(())
}

#[test]
fn the_handshake_has_only_the_time_that_the_connection_left() {
    let proxy = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).unwrap();
    let port = proxy.local_addr().unwrap().port();
    std::thread::spawn(move || proxy.accept().map(|(client, _)| slow_proxy_to_a_silent_server(client)));
    let harness = harness();
    harness.open_network("");
    let proxy = EgressProxyResponse::new("127.0.0.1", port.into(), "a", "b", 10_000, 1000);
    harness.answer("egress.proxy", move |()| Ok(proxy.clone()));
    let client = harness.create(json!({ "timeout": 2 }));
    let started = Instant::now();
    get(&client, "https://localhost/").unwrap_err();
    let taken = started.elapsed();
    assert!(taken < Duration::from_secs(3), "{taken:?}");
}
