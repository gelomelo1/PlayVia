# Assets

Assets holds static files that Infrastructure ships with the application and
copies to the build output. `playvia-minecraft-server.zip` is the development
sample package that `DevelopmentSampleDataSeeder` uploads through the version
upload pipeline when no ZIP is found in `Storage__UploadSourceDirectory`. Its PlayVia tokens use the IDs of the corresponding manifest fields.
It pins the `itzg/minecraft-server` image by digest and Minecraft to 26.3, so every server
created from it runs the same software, and it publishes only the container port (25565):
the host port is chosen at deployment, so several servers can run on one machine.

All three samples set `ONLINE_MODE: "FALSE"`, so players can join without an official
Minecraft account during development. Do not use this setting for public servers.

`playvia-minecraft-fabric-server.zip` (Fabric on the latest Minecraft release) and
`playvia-minecraft-paper-server.zip` (the latest Paper) are the other sample
packages. Paper is the only sample runtime that reports loaded chunks
(`/paper chunkinfo`); all samples keep the itzg image's default RCON, whose
password the image generates inside the container.
