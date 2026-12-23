//! Calls to the host that do not block.

use reeve_plugin::harness::Harness;
use reeve_plugin::{CallHost, Error, Result, plugin};

fn asking() -> Harness {
    let ask = |host: &CallHost<'_>, numbers: Vec<i64>| -> Result<Vec<i64>> {
        let halves: Vec<_> = numbers
            .iter()
            .map(|number| host.call_async("test.half", number))
            .collect();
        futures::executor::block_on(futures::future::try_join_all(halves))
    };
    let harness = Harness::new(plugin::<()>("asking").on_type("test.ask", ask));
    harness.answer("test.half", |number: i64| match number % 2 {
        0 => Ok(number / 2),
        _ => Err(Error::coded("ODD", format!("{number} is odd"))),
    });
    harness
}

#[test]
fn several_calls_are_awaited_at_once() {
    assert_eq!(asking().call::<_, Vec<i64>>("test.ask", &[2, 4, 6]).unwrap(), [1, 2, 3]);
}

#[test]
fn a_failure_reaches_the_future() {
    let error = asking().call::<_, Vec<i64>>("test.ask", &[2, 3]).unwrap_err();
    assert_eq!(error, Error::coded("ODD", "3 is odd"));
}
