# Processes of a plugin

A pool runs plugin code in processes, as many as its replica count says. This page says which code runs in which
process and what that asks of a plugin. The rules hold whenever a pool runs more than one process.

## An instance has a process of its own

A plugin instance, the `IReevePlugin` that `IPluginFactory.Create` returns, runs in one pool process. It starts, runs
and stops there, and the state it keeps in its fields is its own.

While the pool changes its membership, an instance can briefly run twice, in the old process and in the new one. A
plugin that holds an exclusive resource, such as a serial port or a radio, tolerates a second open attempt that fails,
or retries it.

## When the instance is deleted

A plugin that registered something outside Reeve, such as a client at a vendor or a pairing with a device, implements
`IInstanceRemovalHandler`. When an operator deletes the instance, the host stops it, calls `OnInstanceRemovingAsync` on the
same object and then disposes it:

- The configuration, stored secrets and granted network access still work. Keep the client the release needs usable
  until `DisposeAsync`, because `StopAsync` has already run.
- A connection lease and the instance's sidecar workloads may be gone. Devices, state and health are no longer reported.
- The call has 15 s. After that it is cancelled and no longer waited for. A failure is recorded, and the instance is
  deleted all the same.
- It is not called when the instance is stopped, disabled, reloaded, updated or moved to another pool, nor when the
  deleted instance was not running.
- The host does not retry it, and it can run again for the same instance. What is already gone counts as released.

`DescribeInstanceRemoval` returns one sentence for the delete dialog, for example that the accessory is unpaired.

## Other code may run in several processes at once

Code of a type that is not an instance may run in several processes of the pool at the same time:

- the factory and everything it provides: `IPluginFactory`, `IConfigFlowFactory` and `IRepairFlowFactory` are
  implemented on a factory,
- the static constructors and module initializers of the build: they run in every process that loads it, including a
  process that only describes the type,
- workflow blocks (`IWorkflowBlockFactory` and the `IWorkflowBlockPlugin` it creates, both from the
  `ReeveWorkflow.Abstractions` package),
- configuration flows (`IConfigFlowFactory`), repair flows (`IRepairFlow`) and action flows (`IInstanceActionFlow`),
- alert subscribers (`ISystemAlertSubscriber`).

An action flow belongs here although the instance provides it through `IInstanceActionFlowProvider`: the provider is
instance code, but the host steps the flow in a flow scope, in any process.

Such code keeps no shared state in statics, and no other process-wide state that it expects to be the only copy: a
`static` field or property, a singleton, a process-wide cache, a lock that is meant to serialise work across callers,
a file or port that only one process may hold. Each process has its own copy, so two copies disagree and a lock in one
does not stop the other. State the code needs between calls belongs to the object the host created for it, or to what
the host gives the plugin through `IPluginHostServices`. An entry of the distributed cache (`IPluginDistributedCache`)
may be gone at any time, so keep there only what the code can fetch or compute again; what must last goes into the
settings store or object storage.

Type-level code does not assume that the instance lives in its own process. It reaches the instance only through the
host.

## A plugin that needs exactly one process

A plugin whose code cannot run in two processes at once says so in its own documentation, and tells its users to give
it a dedicated pool with one replica, which is the default. A pool with one process runs the code once. The pool's
required process count does not limit its processes: it only decides whether Reeve raises an alert when the pool is
away. The SDK has no means to force this and takes no dependency for it: the choice of the pool is the user's.
