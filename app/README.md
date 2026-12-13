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

## Release signing keystore (Windows cmd)

Release builds (`-c Release`) are signed with the keystore set in `TodoLists.csproj`:
`AndroidSigningKeyStore` = `C:\keys\myapp.keystore`, `AndroidSigningKeyAlias` = `com.wiizl`, and the passwords in
`AndroidSigningStorePass` / `AndroidSigningKeyPass`. Everything below uses placeholders: replace `<STORE_PASSWORD>`
and `<KEY_PASSWORD>` with your own and never commit real passwords.

IMPORTANT: Google Play only accepts updates signed with the same upload key. If the app is already on Play, restore
the existing `myapp.keystore` from your backup instead of making a new one. A new key means asking Play Console for an
upload key reset (step 6).

1. Find keytool. It ships with the JDK that Visual Studio installs (Microsoft OpenJDK):

       where keytool
       dir /b "C:\Program Files\Microsoft\jdk-*"
       set PATH=%PATH%;C:\Program Files\Microsoft\jdk-17.0.x-hotspot\bin

   Use the folder name the `dir` command printed. Skip the last line if `where keytool` already finds it.

2. Create the folder and generate the keystore (keystore path and alias must match the csproj):

       mkdir C:\keys
       keytool -genkeypair -v -keystore C:\keys\myapp.keystore -alias com.wiizl -keyalg RSA -keysize 2048 -validity 10000 -storepass <STORE_PASSWORD> -keypass <STORE_PASSWORD> -dname "CN=<YOUR_NAME>, O=<ORG>, C=<COUNTRY_CODE>"

   Leave out `-storepass`, `-keypass` and `-dname` to be asked for them instead. New keystores are PKCS12, where the
   key password is always the same as the store password, so use one password for both.

3. Check it, and get the SHA-1 / SHA-256 fingerprints (needed e.g. for Firebase or Google sign-in):

       keytool -list -v -keystore C:\keys\myapp.keystore -alias com.wiizl

4. Build a signed release (.aab) without passwords in the csproj, by passing them on the command line
   (`<KEY_PASSWORD>` is the same as `<STORE_PASSWORD>` for a keystore made in step 2):

       cd /d C:\Projects\todo\app
       dotnet publish -f net10.0-android -c Release -p:AndroidSigningStorePass=<STORE_PASSWORD> -p:AndroidSigningKeyPass=<KEY_PASSWORD>

   Or keep them in environment variables and let the build read them with the `env:` prefix:

       set TODO_STORE_PASS=<STORE_PASSWORD>
       set TODO_KEY_PASS=<KEY_PASSWORD>
       dotnet publish -f net10.0-android -c Release -p:AndroidSigningStorePass=env:TODO_STORE_PASS -p:AndroidSigningKeyPass=env:TODO_KEY_PASS

   The signed bundle is `bin\Release\net10.0-android\publish\com.wiizl.todolists-Signed.aab`. Upload that one to Play.
   To use a keystore somewhere else, also add `-p:AndroidSigningKeyStore=<PATH_TO_KEYSTORE>` (and
   `-p:AndroidSigningKeyAlias=<ALIAS>` if the alias differs).

5. Back up `C:\keys\myapp.keystore` and its password somewhere outside this repo (password manager, cloud drive).
   Never put the keystore in git.

6. Only if the upload key was lost: export the new key's certificate and upload it in Play Console under
   Test and release > App integrity > Play app signing > Request upload key reset:

       keytool -export -rfc -keystore C:\keys\myapp.keystore -alias com.wiizl -file upload_certificate.pem
