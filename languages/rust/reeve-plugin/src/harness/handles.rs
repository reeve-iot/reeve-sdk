use std::collections::HashMap;
use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::mpsc::Sender;
use std::sync::{Arc, Condvar, LazyLock, Mutex};
use std::time::Duration;

use super::calls::Ticket;
use super::{State, locked};
use crate::{Error, Result, sys};

static NEXT: AtomicUsize = AtomicUsize::new(1);
static HOSTS: LazyLock<Mutex<HashMap<usize, Arc<Scope>>>> = LazyLock::new(Mutex::default);
static REPLIES: LazyLock<Mutex<HashMap<usize, Reply>>> = LazyLock::new(Mutex::default);

pub(super) fn next_id() -> usize {
    NEXT.fetch_add(1, Ordering::Relaxed)
}

struct Reply {
    answer: Sender<Result<String>>,
    host: Option<Arc<HostHandle>>,
    ticket: Arc<Ticket>,
}

pub(super) struct Scope {
    pub(super) state: Arc<State>,
    cancelled: Mutex<bool>,
    changed: Condvar,
}

impl Scope {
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
}

pub(super) struct HostHandle(usize);

impl HostHandle {
    pub(super) fn open(state: &Arc<State>) -> Self {
        let id = next_id();
        let scope = Scope {
            state: state.clone(),
            cancelled: Mutex::new(false),
            changed: Condvar::new(),
        };
        locked(&HOSTS).insert(id, Arc::new(scope));
        Self(id)
    }

    pub(super) fn find(raw: *mut sys::reeve_host) -> Result<Arc<Scope>> {
        let scope = locked(&HOSTS).get(&raw.addr()).cloned();
        scope.ok_or_else(|| Error::coded("INVALID_STATE", "the instance or the call of this host has ended"))
    }

    pub(super) fn raw(&self) -> *mut sys::reeve_host {
        std::ptr::without_provenance_mut(self.0)
    }

    pub(super) fn cancel(&self) {
        if let Ok(scope) = Self::find(self.raw()) {
            scope.cancel();
        }
    }
}

impl Drop for HostHandle {
    fn drop(&mut self) {
        locked(&HOSTS).remove(&self.0);
    }
}

pub(super) fn open_reply(answer: Sender<Result<String>>, host: Option<Arc<HostHandle>>, ticket: Arc<Ticket>) -> usize {
    let id = next_id();
    locked(&REPLIES).insert(id, Reply { answer, host, ticket });
    id
}

pub(super) fn close_reply(raw: *mut sys::reeve_reply, result: Result<String>) {
    let reply = locked(&REPLIES).remove(&raw.addr());
    if let Some(Reply { answer, host, ticket }) = reply {
        drop(host);
        let _ = answer.send(result);
        drop(ticket);
    }
}
