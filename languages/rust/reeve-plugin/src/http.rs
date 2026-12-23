use std::collections::{HashMap, HashSet};
use std::fmt;
use std::io::{Read, Write};
use std::sync::{Arc, Mutex, MutexGuard, PoisonError};
use std::time::Duration;

use rustls::client::danger::{HandshakeSignatureValid, ServerCertVerified, ServerCertVerifier};
use rustls::client::{WebPkiServerVerifier, verify_server_name};
use rustls::crypto::{CryptoProvider, aws_lc_rs};
use rustls::pki_types::pem::PemObject;
use rustls::pki_types::{CertificateDer, ServerName, UnixTime};
use rustls::server::ParsedCertificate;
use rustls::{
    CertificateError, ClientConfig, ClientConnection, DigitallySignedStruct, RootCertStore, SignatureScheme,
    StreamOwned,
};
use ureq::config::Config;
use ureq::unversioned::resolver::DefaultResolver;
use ureq::unversioned::transport::time::{self, Instant};
use ureq::unversioned::transport::{
    Buffers, ConnectionDetails, Connector, Either, LazyBuffers, NextTimeout, SocksConnector, Transport,
    TransportAdapter,
};
use ureq::{Agent, Proxy, ProxyProtocol};
use x509_parser::time::ASN1Time;

use crate::records::{EgressProxyResponse, TlsAcceptedRequest, TlsProblem, TlsRejectedRequest};
use crate::{CallHost, Host, Result};

/// How an HTTP client of [`CallHost::http`] behaves.
#[derive(Clone, Debug, Default)]
pub struct HttpOptions {
    timeout: Option<Duration>,
    pins: HashMap<String, Vec<String>>,
}

impl HttpOptions {
    /// The usual behaviour: 100 seconds for a request, and the certificates that the home trusts.
    pub fn new() -> Self {
        Self::default()
    }

    /// How long a request may take, its answer included.
    #[must_use]
    pub fn timeout(mut self, timeout: Duration) -> Self {
        self.timeout = Some(timeout);
        self
    }

    /// Trusts exactly the certificate with this SHA-256 for a host, whoever issued it, and no other one. A second pin for
    /// the same host allows both. This is how a plugin talks to a device that made its certificate itself.
    #[must_use]
    pub fn pin(mut self, host: &str, sha256: &str) -> Self {
        let digits = sha256.chars().filter(char::is_ascii_hexdigit).collect::<String>();
        let pins = self.pins.entry(host.to_ascii_lowercase()).or_default();
        pins.push(digits.to_ascii_uppercase());
        self
    }
}

impl CallHost<'_> {
    /// An HTTP client that goes the way the household allows: through the egress proxy, with the certificate
    /// authorities that the home trusts. Certificates that are refused appear in the panel, where people can accept
    /// them.
    ///
    /// An instance makes the client once and keeps it: that is quicker, and clones share their connections. The client
    /// asks for the proxy again whenever it opens a connection, so it follows the proxy to a new address. When the host
    /// cannot say where the proxy is, the client tries the address it had last.
    ///
    /// A workflow block asks [`script_http_check`](Self::script_http_check) whether it may call an address before it does.
    ///
    /// ```no_run
    /// # fn read(host: &reeve_plugin::Host) -> reeve_plugin::Result<()> {
    /// use reeve_plugin::HttpOptions;
    ///
    /// let http = host.http(&HttpOptions::new())?;
    /// let page = http.get("https://example.com/").call()?.body_mut().read_to_string()?;
    /// # Ok(())
    /// # }
    /// ```
    pub fn http(&self, options: &HttpOptions) -> Result<Agent> {
        let proxy = self.egress_proxy()?;
        let config = Config::builder()
            .proxy(Some(socks(&proxy)?))
            .timeout_connect(Some(Duration::from_millis(proxy.connect_timeout_ms.try_into()?)))
            .timeout_global(Some(options.timeout.unwrap_or(Duration::from_secs(100))))
            .build();
        let tls = TlsConnector {
            host: Host::new(self.raw()),
            trust: Arc::new(Trust::new(&self.tls_trust()?.certificates_pem)?),
            pins: options.pins.clone(),
            accepted: Mutex::default(),
        };
        let proxy = ProxyConnector {
            host: Host::new(self.raw()),
            last: Mutex::new(proxy),
        };
        let connector = ().chain(proxy).chain(tls);
        Ok(Agent::with_parts(config, connector, DefaultResolver::default()))
    }
}

fn locked<T>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
}

fn socks(proxy: &EgressProxyResponse) -> Result<Proxy> {
    let socks = Proxy::builder(ProxyProtocol::Socks5h)
        .host(&proxy.host)
        .port(proxy.port.try_into()?)
        .username(&proxy.username)
        .password(&proxy.password);
    Ok(socks.build()?)
}

struct ProxyConnector {
    host: Host,
    last: Mutex<EgressProxyResponse>,
}

impl ProxyConnector {
    fn current(&self) -> Result<Proxy> {
        let current = self.host.egress_proxy();
        let mut last = locked(&self.last);
        if let Ok(proxy) = current {
            *last = proxy;
        }
        socks(&last)
    }
}

impl fmt::Debug for ProxyConnector {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("ProxyConnector")
    }
}

impl Connector<()> for ProxyConnector {
    type Out = <SocksConnector as Connector>::Out;

    fn connect(&self, details: &ConnectionDetails, chained: Option<()>) -> Result<Option<Self::Out>, ureq::Error> {
        let proxy = self
            .current()
            .map_err(|error| std::io::Error::other(error.to_string()))?;
        let config = Config::builder()
            .proxy(Some(proxy))
            .ip_family(details.config.ip_family())
            .input_buffer_size(details.config.input_buffer_size())
            .output_buffer_size(details.config.output_buffer_size())
            .no_delay(details.config.no_delay())
            .build();
        let details = ConnectionDetails {
            uri: details.uri,
            addrs: details.addrs.clone(),
            config: &config,
            request_level: details.request_level,
            resolver: details.resolver,
            now: details.now,
            timeout: details.timeout,
            current_time: details.current_time.clone(),
            run_connector: details.run_connector.clone(),
            register_shutdown: details.register_shutdown.clone(),
        };
        SocksConnector::default().connect(&details, chained)
    }
}

fn thumbprint(certificate: &[u8]) -> String {
    let digest = ::aws_lc_rs::digest::digest(&::aws_lc_rs::digest::SHA256, certificate);
    digest.as_ref().iter().map(|byte| format!("{byte:02X}")).collect()
}

fn ureq_error(error: rustls::Error) -> ureq::Error {
    std::io::Error::other(error).into()
}

fn provider() -> Arc<CryptoProvider> {
    Arc::new(aws_lc_rs::default_provider())
}

#[derive(Debug)]
struct Trust {
    authorities: Arc<WebPkiServerVerifier>,
    listed: Vec<CertificateDer<'static>>,
}

impl Trust {
    fn new(listed_pem: &str) -> Result<Self> {
        let listed = CertificateDer::pem_slice_iter(listed_pem.as_bytes()).collect::<Result<Vec<_>, _>>()?;
        let mut roots = RootCertStore::empty();
        roots.add_parsable_certificates(rustls_native_certs::load_native_certs().certs);
        roots.add_parsable_certificates(listed.iter().cloned());
        let authorities = WebPkiServerVerifier::builder_with_provider(Arc::new(roots), provider()).build()?;
        Ok(Self { authorities, listed })
    }

    fn lists(&self, certificate: &CertificateDer<'_>, name: &ServerName<'_>, now: UnixTime) -> bool {
        self.listed.contains(certificate) && in_time(certificate, now) && is_for(certificate, name)
    }
}

fn in_time(certificate: &CertificateDer<'_>, now: UnixTime) -> bool {
    let now = i64::try_from(now.as_secs())
        .ok()
        .and_then(|now| ASN1Time::from_timestamp(now).ok());
    let certificate = x509_parser::parse_x509_certificate(certificate);
    matches!((certificate, now), (Ok((_, certificate)), Some(now)) if certificate.validity().is_valid_at(now))
}

fn is_for(certificate: &CertificateDer<'_>, name: &ServerName<'_>) -> bool {
    ParsedCertificate::try_from(certificate).is_ok_and(|certificate| verify_server_name(&certificate, name).is_ok())
}

struct TlsConnector {
    host: Host,
    trust: Arc<Trust>,
    pins: HashMap<String, Vec<String>>,
    accepted: Mutex<HashSet<(String, u16)>>,
}

impl TlsConnector {
    fn report_accepted(&self, name: &str, port: u16) {
        let mut accepted = locked(&self.accepted);
        if accepted.insert((name.to_owned(), port)) {
            let _ = self.host.tls_accepted(&TlsAcceptedRequest::new(name, port.into()));
        }
    }

    fn report_refused(&self, name: &str, port: u16, refused: &Refused) {
        locked(&self.accepted).remove(&(name.to_owned(), port));
        let mut report = TlsRejectedRequest::new(name, port.into(), vec![refused.problem], "");
        report.chain_status = Some(vec![refused.reason.clone()]);
        report.thumbprint_sha256 = Some(thumbprint(&refused.certificate));
        if let Ok((_, certificate)) = x509_parser::parse_x509_certificate(&refused.certificate) {
            let validity = certificate.validity();
            report.issuer = certificate.issuer().to_string();
            report.subject = Some(certificate.subject().to_string());
            report.not_before = jiff::Timestamp::from_second(validity.not_before.timestamp()).ok();
            report.not_after = jiff::Timestamp::from_second(validity.not_after.timestamp()).ok();
        }
        let _ = self.host.tls_rejected(&report);
    }
}

impl fmt::Debug for TlsConnector {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("TlsConnector")
    }
}

impl<In: Transport> Connector<In> for TlsConnector {
    type Out = Either<In, TlsTransport>;

    fn connect(&self, details: &ConnectionDetails, chained: Option<In>) -> Result<Option<Self::Out>, ureq::Error> {
        let Some(transport) = chained else { return Ok(None) };
        if !details.needs_tls() || transport.is_tls() {
            return Ok(Some(Either::A(transport)));
        }
        let name = details.uri.host().unwrap_or_default().trim_matches(['[', ']']);
        let port = details.uri.port_u16().unwrap_or(443);
        let server = ServerName::try_from(name.to_owned()).map_err(|_| ureq::Error::HostNotFound)?;
        let check = Arc::new(Check {
            trust: self.trust.clone(),
            pins: self.pins.get(&name.to_ascii_lowercase()).cloned(),
            refused: Mutex::default(),
        });
        let config = ClientConfig::builder_with_provider(provider())
            .with_safe_default_protocol_versions()
            .map_err(ureq_error)?
            .dangerous()
            .with_custom_certificate_verifier(check.clone())
            .with_no_client_auth();
        let mut connection = ClientConnection::new(Arc::new(config), server).map_err(ureq_error)?;
        let mut socket = TransportAdapter::new(transport.boxed(), details.current_time.clone());
        socket.set_timeout(remaining_time(details));
        if let Err(failure) = connection.complete_io(&mut socket) {
            if let Some(refused) = locked(&check.refused).take() {
                self.report_refused(name, port, &refused);
            }
            return Err(failure.into());
        }
        self.report_accepted(name, port);
        let config = details.config;
        Ok(Some(Either::B(TlsTransport {
            buffers: LazyBuffers::new(config.input_buffer_size(), config.output_buffer_size()),
            stream: StreamOwned::new(connection, socket),
        })))
    }
}

fn remaining_time(details: &ConnectionDetails) -> NextTimeout {
    let mut timeout = details.timeout;
    if let (time::Duration::Exact(after), Instant::Exact(started), Instant::Exact(now)) =
        (timeout.after, details.now, (details.current_time)())
    {
        timeout.after = after.saturating_sub(now.saturating_duration_since(started)).into();
    }
    timeout
}

struct Refused {
    certificate: Vec<u8>,
    problem: TlsProblem,
    reason: String,
}

#[derive(Debug)]
struct Check {
    trust: Arc<Trust>,
    pins: Option<Vec<String>>,
    refused: Mutex<Option<Refused>>,
}

impl fmt::Debug for Refused {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(&self.reason)
    }
}

impl ServerCertVerifier for Check {
    fn verify_server_cert(
        &self,
        end_entity: &CertificateDer<'_>,
        intermediates: &[CertificateDer<'_>],
        server_name: &ServerName<'_>,
        ocsp_response: &[u8],
        now: UnixTime,
    ) -> Result<ServerCertVerified, rustls::Error> {
        let verdict = match &self.pins {
            Some(pins) if pins.contains(&thumbprint(end_entity)) => Ok(ServerCertVerified::assertion()),
            Some(_) => Err(CertificateError::ApplicationVerificationFailure.into()),
            None if self.trust.lists(end_entity, server_name, now) => Ok(ServerCertVerified::assertion()),
            None => {
                let authorities = &self.trust.authorities;
                authorities.verify_server_cert(end_entity, intermediates, server_name, ocsp_response, now)
            }
        };
        if let Err(error) = &verdict {
            *locked(&self.refused) = Some(Refused {
                certificate: end_entity.to_vec(),
                problem: problem(error),
                reason: error.to_string(),
            });
        }
        verdict
    }

    fn verify_tls12_signature(
        &self,
        message: &[u8],
        certificate: &CertificateDer<'_>,
        signature: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        self.trust
            .authorities
            .verify_tls12_signature(message, certificate, signature)
    }

    fn verify_tls13_signature(
        &self,
        message: &[u8],
        certificate: &CertificateDer<'_>,
        signature: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        self.trust
            .authorities
            .verify_tls13_signature(message, certificate, signature)
    }

    fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
        self.trust.authorities.supported_verify_schemes()
    }
}

fn problem(error: &rustls::Error) -> TlsProblem {
    match error {
        rustls::Error::InvalidCertificate(
            CertificateError::NotValidForName | CertificateError::NotValidForNameContext { .. },
        ) => TlsProblem::NameMismatch,
        _ => TlsProblem::ChainErrors,
    }
}

struct TlsTransport {
    buffers: LazyBuffers,
    stream: StreamOwned<ClientConnection, TransportAdapter>,
}

impl fmt::Debug for TlsTransport {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("TlsTransport")
    }
}

impl Transport for TlsTransport {
    fn buffers(&mut self) -> &mut dyn Buffers {
        &mut self.buffers
    }

    fn transmit_output(&mut self, amount: usize, timeout: NextTimeout) -> Result<(), ureq::Error> {
        self.stream.sock.set_timeout(timeout);
        self.stream.write_all(&self.buffers.output()[..amount])?;
        Ok(())
    }

    fn await_input(&mut self, timeout: NextTimeout) -> Result<bool, ureq::Error> {
        self.stream.sock.set_timeout(timeout);
        let read = self.stream.read(self.buffers.input_append_buf())?;
        self.buffers.input_appended(read);
        Ok(read > 0)
    }

    fn is_open(&mut self) -> bool {
        self.stream.sock.get_mut().is_open()
    }

    fn is_tls(&self) -> bool {
        true
    }
}
