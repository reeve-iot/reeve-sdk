use std::collections::HashMap;
use std::sync::{Arc, Condvar, Mutex, PoisonError, Weak};

use super::handles::{HostHandle, next_id};
use super::{PATIENCE, locked};

struct Call {
    instance: usize,
    host: Weak<HostHandle>,
}

#[derive(Default)]
pub(super) struct Calls {
    running: Mutex<HashMap<usize, Call>>,
    fewer: Condvar,
}

impl Calls {
    pub(super) fn begin(self: &Arc<Self>, instance: usize, host: Option<&Arc<HostHandle>>) -> Arc<Ticket> {
        let id = next_id();
        let host = host.map_or_else(Weak::new, Arc::downgrade);
        locked(&self.running).insert(id, Call { instance, host });
        Arc::new(Ticket {
            id,
            calls: self.clone(),
        })
    }

    pub(super) fn give_up(&self, instance: Option<usize>) -> bool {
        let concerns = |call: &Call| instance.is_none_or(|instance| call.instance == instance);
        let running = locked(&self.running);
        let hosts: Vec<_> = running
            .values()
            .filter(|call| concerns(call))
            .filter_map(|call| call.host.upgrade())
            .collect();
        for host in &hosts {
            host.cancel();
        }
        let waited = self
            .fewer
            .wait_timeout_while(running, PATIENCE, |running| running.values().any(concerns));
        let (running, _) = waited.unwrap_or_else(PoisonError::into_inner);
        !running.values().any(concerns)
    }
}

pub(super) struct Ticket {
    id: usize,
    calls: Arc<Calls>,
}

impl Drop for Ticket {
    fn drop(&mut self) {
        locked(&self.calls.running).remove(&self.id);
        self.calls.fewer.notify_all();
    }
}
