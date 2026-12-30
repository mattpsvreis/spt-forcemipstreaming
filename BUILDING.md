# Building

Requires the .NET 10 SDK and an SPT 5.0 install to reference.

1. Build from this folder:
   ```
   dotnet build -c Release
   ```
   Pass `-p:GameDir=C:\path\to\your\SPT install` if the game is not at `D:\SPT_5.0`.
2. Copy `bin/Release/ForceMipStreaming.dll` to `BepInEx/plugins/ForceMipStreaming/` in the game folder.

Add `-p:DeployToGame=true` to copy the DLL there after the build.

The game's own DLLs are referenced from the SPT install and are not copied into the output.
