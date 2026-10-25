# Monitoring

Game-specific monitor adapters implementing the application-owned
`IGameMonitor`. `MinecraftServerListPingMonitor` (`minecraft-slp`) queries a
Minecraft Java server with the Server List Ping protocol and reports
reachability, version and protocol, online and maximum players, and the MOTD.
It never reports values SLP cannot provide (such as TPS). Adapters only read
snapshots; they never change a server's lifecycle state. Container-level
monitoring goes through the deployment strategy and `IContainerRuntime`.
