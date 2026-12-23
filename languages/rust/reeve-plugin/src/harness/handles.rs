use std::collections::HashMap;
use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::mpsc::Sender;
use std::sync::{Arc, Condvar, LazyLock, Mutex, Weak};
use std::time::Duration;

use super::calls::Ticket;
use super::rules::{Scope, check_ask};
use super::{State, locked};
use crate::{Error, Level, Result, codes, sys};

static NEXT: AtomicUsize = AtomicUsize::new(1);
static HOSTS: LazyLock<Mutex<HashMap<usize, Arc<OpenHost>>>> = LazyLock::new(Mutex::default);
static REPLIES: LazyLock<Mutex<HashMap<usize, Reply>>> = LazyLock::new(Mutex::default);

const ANSWERED_AGAIN: &str = "The plugin answered a call a second time. Such answers are ignored; this is said once.";

pub(super) fn next_id() -> usize {
    NEXT.fetch_add(1, Ordering::Relaxed)
}

struct Reply {
    state: Weak<State>,
    waiting: Option<Waiting>,
}

struct Waiting {
    answer: Sender<Result<String>>,
    host: Option<Arc<HostHandle>>,
    ticket: Arc<Ticket>,
}

pub(super) struct OpenHost {
    pub(super) state: Arc<State>,
    scope: Scope,
    within: Option<String>,
    cancelled: Mutex<bool>,
    changed: Condvar,
}

impl OpenHost {
    fn cancel(&self) {
        *locked(&self.cancelled) = true;
        self.changed.notify_all();
    }

    pub(super) fn wait_cancelled(&self, time: Duration) -> bool {
        let waited = self
            .changed
            .wait_timeout_while(locked(&self.cancelled), time, |cancelled| !*cancelled);
        waited.is_ok_and(|(cancelled, _)| *cancelled)
    }

    pub(super) fn ask(&self, operation: &str, request: &str) -> Result<String> {
        check_ask(self.scope, self.within.as_deref(), operation)?;
        self.check_not_given_up()?;
        let answer = self.state.ask(operation, request);
        self.check_not_given_up()?;
        answer
    }

    fn check_not_given_up(&self) -> Result<()> {
        if self.within.is_some() && *locked(&self.cancelled) {
            return Err(Error::coded(codes::CANCELLED, "The call of this host was given up."));
        }
        Ok(())
    }
}

pub(super) struct HostHandle(usize);

impl HostHandle {
    pub(super) fn of_instance(state: &Arc<State>) -> Self {
        Self::open(state, Scope::Instance, None)
    }

    pub(super) fn of_call(state: &Arc<State>, operation: &str, has_instance: bool) -> Self {
        let scope = Scope::of_call(operation, has_instance);
        Self::open(state, scope, Some(operation.to_owned()))
    }

    fn open(state: &Arc<State>, scope: Scope, within: Option<String>) -> Self {
        let id = next_id();
        let host = OpenHost {
            state: state.clone(),
            scope,
            within,
            cancelled: Mutex::new(false),
            changed: Condvar::new(),
        };
        locked(&HOSTS).insert(id, Arc::new(host));
        Self(id)
    }

    pub(super) fn find(raw: *mut sys::reeve_host) -> Result<Arc<OpenHost>> {
        if raw.is_null() {
            return Err(Error::coded(codes::INVALID_ARGUMENT, "host is NULL."));
        }
        let host = locked(&HOSTS).get(&raw.addr()).cloned();
        host.ok_or_else(|| Error::coded(codes::INVALID_STATE, "The instance or the call of this host has ended."))
    }

    pub(super) fn raw(&self) -> *mut sys::reeve_host {
        std::ptr::without_provenance_mut(self.0)
    }

    pub(super) fn cancel(&self) {
        if let Ok(host) = Self::find(self.raw()) {
            host.cancel();
        }
    }
}

impl Drop for HostHandle {
    fn drop(&mut self) {
        locked(&HOSTS).remove(&self.0);
    }
}

pub(super) fn open_reply(
    state: &Arc<State>,
    answer: Sender<Result<String>>,
    host: Option<Arc<HostHandle>>,
    ticket: Arc<Ticket>,
) -> usize {
    let id = next_id();
    let reply = Reply {
        state: Arc::downgrade(state),
        waiting: Some(Waiting { answer, host, ticket }),
    };
    locked(&REPLIES).insert(id, reply);
    id
}

pub(super) fn close_reply(raw: *mut sys::reeve_reply, result: Result<String>) {
    let found = locked(&REPLIES)
        .get_mut(&raw.addr())
        .map(|reply| (reply.waiting.take(), reply.state.upgrade()));
    match found {
        Some((Some(Waiting { answer, host, ticket }), _)) => {
            drop(host);
            let _ = answer.send(result);
            drop(ticket);
        }
        Some((None, Some(state))) => state.log_once(Level::Warning, ANSWERED_AGAIN),
        _ => {}
    }
}
