use std::fmt;

use serde::Deserialize;
use serde_json::Value;

/// The result of everything that can fail in a plugin.
pub type Result<T, E = Error> = std::result::Result<T, E>;

/// A failure: a message for people, and optionally a code and details for programs.
///
/// Every error type converts into it, so `?` works on the errors of other crates. Such an error has the text of the
/// original and its causes, and no code.
///
/// ```
/// use reeve_plugin::{Error, Result};
///
/// fn port(text: &str) -> Result<u16> {
///     let port = text.parse()?;
///     if port == 0 {
///         return Err(Error::coded("PORT_ZERO", "port 0 cannot be used"));
///     }
///     Ok(port)
/// }
///
/// assert_eq!(port("0").unwrap_err().code(), Some("PORT_ZERO"));
/// assert_eq!(port("x").unwrap_err().code(), None);
/// ```
#[derive(Clone, PartialEq, Deserialize)]
pub struct Error {
    #[serde(default)]
    code: Option<String>,
    #[serde(default)]
    message: String,
    #[serde(default)]
    details: Option<Value>,
}

impl Error {
    /// A failure with a message and no code.
    pub fn new(message: impl Into<String>) -> Self {
        Self {
            code: None,
            message: message.into(),
            details: None,
        }
    }

    /// A failure with a code, which a workflow or another caller can match.
    pub fn coded(code: impl Into<String>, message: impl Into<String>) -> Self {
        Self {
            code: Some(code.into()),
            message: message.into(),
            details: None,
        }
    }

    /// The same failure with details, a JSON object.
    #[must_use]
    pub fn with_details(mut self, details: Value) -> Self {
        self.details = Some(details);
        self
    }

    /// The code, if the failure has one. Failures of calls to the host always do.
    pub fn code(&self) -> Option<&str> {
        self.code.as_deref()
    }

    /// The message.
    pub fn message(&self) -> &str {
        &self.message
    }

    #[cfg(feature = "harness")]
    pub(crate) fn to_json(&self) -> String {
        let code = self.code.as_deref().unwrap_or(crate::codes::FAILED);
        serde_json::json!({ "code": code, "message": self.message, "details": self.details }).to_string()
    }

    /// The details, if the failure has any.
    pub fn details(&self) -> Option<&Value> {
        self.details.as_ref()
    }
}

impl fmt::Display for Error {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match &self.code {
            Some(code) => write!(f, "{} ({code})", self.message),
            None => f.write_str(&self.message),
        }
    }
}

impl fmt::Debug for Error {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        fmt::Display::fmt(self, f)
    }
}

impl<E: std::error::Error> From<E> for Error {
    fn from(error: E) -> Self {
        let mut message = error.to_string();
        let mut source = error.source();
        while let Some(cause) = source {
            message = format!("{message}: {cause}");
            source = cause.source();
        }
        Self::new(message)
    }
}
