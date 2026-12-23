//! Calls to the host that do not block.

use reeve_plugin::harness::Harness;
use reeve_plugin::{CallHost, Error, Result, plugin};

const ASK: &str = "alert.deliver";
const HALF: &str = "cache.get";

fn asking() -> Harness {
    let ask = |host: &CallHost<'_>, numbers: Vec<i64>| -> Result<Vec<i64>> {
        let halves: Vec<_> = numbers.iter().map(|number| host.call_async(HALF, number)).collect();
        futures::executor::block_on(futures::future::try_join_all(halves))
    };
    let harness = Harness::new(plugin::<()>("asking").on_type(ASK, ask));
    harness.answer(HALF, |number: i64| match number % 2 {
        0 => Ok(number / 2),
        _ => Err(Error::coded("ODD", format!("{number} is odd"))),
    });
    harness
}

#[test]
fn several_calls_are_awaited_at_once() {
    assert_eq!(asking().call::<_, Vec<i64>>(ASK, &[2, 4, 6]).unwrap(), [1, 2, 3]);
}

#[test]
fn a_failure_reaches_the_future() {
    let error = asking().call::<_, Vec<i64>>(ASK, &[2, 3]).unwrap_err();
    assert_eq!(error, Error::coded("ODD", "3 is odd"));
}
