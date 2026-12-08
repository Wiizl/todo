# Todo Lists (.NET MAUI, Android)

Prerequisites: .NET 10 SDK + MAUI workload  ->  dotnet workload install maui-android

Run on emulator/device:   dotnet build -t:Run -f net10.0-android
Build APK:                dotnet publish -f net10.0-android -c Release

Data is stored in data.json inside the app's private data directory (FileSystem.AppDataDirectory).

Backup: after logging in (Backup tab), every save is uploaded to the TodoLists API in ../server/.
On a new phone, log in with the same username and password to restore. See ../server/README.md to run and deploy the API,
then set ApiUrl in Services/CloudSync.cs.

Updates: the app asks Google Play (In-App Updates API) about once an hour in the background and notifies when a
new version is out, and shows Play's update screen when opened. Works only for installs from Play, not debug builds.
See Platforms/Android/Updates/.
