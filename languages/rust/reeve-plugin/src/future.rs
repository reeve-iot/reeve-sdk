use std::ffi::{c_char, c_void};
use std::future::Future;
use std::pin::Pin;
use std::sync::{Arc, Mutex, PoisonError};
use std::task::{Context, Poll, Waker};

use serde::Serialize;
use serde::de::DeserializeOwned;

use crate::text::{borrowed, c_text};
use crate::{CallHost, Result, json, sys};

#[derive(Default)]
struct Slot {
    answer: Option<Result<String>>,
    waker: Option<Waker>,
}

struct Answer(Arc<Mutex<Slot>>);

impl Future for Answer {
    type Output = Result<String>;

    fn poll(self: Pin<&mut Self>, context: &mut Context<'_>) -> Poll<Self::Output> {
        let mut slot = self.0.lock().unwrap_or_else(PoisonError::into_inner);
        match slot.answer.take() {
            Some(answer) => Poll::Ready(answer),
            None => {
                slot.waker = Some(context.waker().clone());
                Poll::Pending
            }
        }
    }
}

unsafe extern "C" fn done(state: *mut c_void, status: i32, response_json: *const c_char, error_json: *const c_char) {
    let slot = unsafe { Arc::from_raw(state.cast::<Mutex<Slot>>()) };
    let answer = if status == sys::REEVE_OK {
        Ok(unsafe { borrowed(response_json) }.into_owned())
    } else {
        Err(json::error(&unsafe { borrowed(error_json) }))
    };
    let waker = {
        let mut slot = slot.lock().unwrap_or_else(PoisonError::into_inner);
        slot.answer = Some(answer);
        slot.waker.take()
    };
    if let Some(waker) = waker {
        waker.wake();
    }
}

impl<'a> CallHost<'a> {
    /// Asks the host like [`call`](Self::call) without blocking the thread. The call begins at once, and any executor
    /// can wait for it. Dropping the future does not take the call back.
    pub fn call_async<Q, R>(
        &self,
        operation: &str,
        request: &Q,
    ) -> impl Future<Output = Result<R>> + Send + use<'a, Q, R>
    where
        Q: Serialize + ?Sized,
        R: DeserializeOwned,
    {
        let name = operation.to_owned();
        let begun = json::write_request(operation, request).and_then(|request| self.begin(operation, &request));
        async move { json::response(&name, &begun?.await?) }
    }

    fn begin(&self, operation: &str, request: &str) -> Result<Answer> {
        let (operation, request) = (c_text(operation), c_text(request));
        let slot = Arc::<Mutex<Slot>>::default();
        let state = Arc::into_raw(slot.clone());
        let status = unsafe {
            sys::reeve_call_async(
                self.raw(),
                operation.as_ptr(),
                request.as_ptr(),
                Some(done),
                state.cast_mut().cast(),
            )
        };
        if status == sys::REEVE_OK {
            return Ok(Answer(slot));
        }
        drop(unsafe { Arc::from_raw(state) });
        Err(crate::host::last_error())
    }
}
