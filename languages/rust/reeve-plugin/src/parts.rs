use std::sync::Arc;

use crate::records::{
    AlertDeliverRequest, AlertSubscribeRequest, AlertUnsubscribeRequest, CommissionResult, DiscoveryScanResponse,
    OnboardingCompleteRequest, OnboardingContext,
};
use crate::{CallHost, Error, Plugin, PluginType, Result, codes};

pub(crate) type TakeAlert = Box<dyn Fn(&CallHost<'_>, AlertDeliverRequest) -> Result<()> + Send + Sync>;

impl<P: Plugin> PluginType<P> {
    /// Adds an alert subscriber under its name in the manifest. `take` gets every alert together
    /// with the subscription it is for.
    ///
    /// The host that `take` gets ends with the delivery. The one that `alert.subscribe` brings lives until the
    /// subscription ends, and the crate does not offer it.
    #[must_use]
    pub fn alert_subscriber(
        mut self,
        name: &str,
        take: impl Fn(&CallHost<'_>, AlertDeliverRequest) -> Result<()> + Send + Sync + 'static,
    ) -> Self {
        self.alerts.insert(name.to_owned(), Box::new(take));
        self.on("alert.subscribe", |call| {
            let request: AlertSubscribeRequest = call.read()?;
            subscriber(&call.plugin.alerts, &request.subscriber).map(|_| ())
        })
        .on("alert.deliver", |call| {
            let request: AlertDeliverRequest = call.read()?;
            subscriber(&call.plugin.alerts, &request.subscriber)?(call.host, request)
        })
        .on("alert.unsubscribe", |call| {
            call.read::<AlertUnsubscribeRequest>().map(|_| ())
        })
    }

    /// Looks for devices that could be added, as a discovery provider of the type `provider_type`. This is
    /// `discovery.scan`.
    #[must_use]
    pub fn discovery(
        self,
        provider_type: &str,
        scan: impl Fn(&Arc<P>, &CallHost<'_>) -> Result<DiscoveryScanResponse> + Send + Sync + 'static,
    ) -> Self {
        self.fact("discoveryProviderType", provider_type.into())
            .on_instance("discovery.scan", move |plugin, host, (): ()| scan(plugin, host))
    }

    /// Brings new devices into the network with the help of an app. `context` gives what the app needs and `complete`
    /// takes the device over. These are `onboarding.context` and `onboarding.complete`.
    #[must_use]
    pub fn onboarding(
        self,
        kind: &str,
        display_name: &str,
        context: impl Fn(&Arc<P>, &CallHost<'_>) -> Result<OnboardingContext> + Send + Sync + 'static,
        complete: impl Fn(&Arc<P>, &CallHost<'_>, OnboardingCompleteRequest) -> Result<CommissionResult>
        + Send
        + Sync
        + 'static,
    ) -> Self {
        self.fact("onboardingKind", kind.into())
            .fact("onboardingDisplayName", display_name.into())
            .on_instance("onboarding.context", move |plugin, host, (): ()| context(plugin, host))
            .on_instance("onboarding.complete", complete)
    }

    /// Says that the plugin is an output although it does not answer `notification.send`. One that does always is.
    #[must_use]
    pub fn output(self) -> Self {
        self.fact("isOutput", true.into())
    }

    /// Keeps other plugins from calling this one, for a plugin that answers `peer.call` only for itself.
    #[must_use]
    pub fn hidden_from_peers(self) -> Self {
        self.fact("exposesPeerCalls", false.into())
    }
}

fn subscriber<'a>(alerts: &'a std::collections::BTreeMap<String, TakeAlert>, name: &str) -> Result<&'a TakeAlert> {
    let missing = || {
        Error::coded(
            codes::NOT_SUPPORTED,
            format!("the plugin has no alert subscriber '{name}'"),
        )
    };
    alerts.get(name).ok_or_else(missing)
}
