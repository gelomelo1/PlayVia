# Assets

Assets holds static files that Infrastructure ships with the application and
copies to the build output. `playvia-minecraft-server.zip` is the development
sample package that `DevelopmentSampleDataSeeder` uploads through the version
upload pipeline when no ZIP is found in `Storage__UploadSourceDirectory`. Its PlayVia tokens use the IDs of the corresponding manifest fields.

`playvia-minecraft-fabric-server.zip` (Fabric on the latest Minecraft release) and
`playvia-minecraft-paper-server.zip` (the latest Paper) are the other sample
packages. Paper is the only sample runtime that reports loaded chunks
(`/paper chunkinfo`); all samples keep the itzg image's default RCON, whose
password the image generates inside the container.
