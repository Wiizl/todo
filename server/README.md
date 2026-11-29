# TodoLists API

A small ASP.NET Core (.NET 10) REST API that backs up and restores the app's `data.json` and category images.
There is no database. Each account's files are stored in a Google Cloud Storage bucket:

```
users.json                        accounts (username, salted PBKDF2 password hash, security stamp)
users/{username}/data.json        that user's lists, beer, karaoke, events
users/{username}/images/*.jpg     that user's category icons
```

A data set shared by every user could later live under `shared/` with its own `/shared/...` endpoints.

Swagger UI is at `/swagger`. To try the API there, call `POST /auth/login`, press **Authorize** and paste the token.

## Endpoints

| Method | Path | What it does |
|---|---|---|
| POST | `/auth/register` | Create an account (needs the invite code) |
| POST | `/auth/login` | Get a token (valid 180 days) |
| POST | `/auth/refresh` | Swap a valid token for a new one |
| POST | `/auth/change-password` | Change password. Other phones get logged out. |
| GET | `/auth/me` | Who the token belongs to |
| GET / PUT | `/data` | Download / upload `data.json`. `ETag` / `If-Match` stop an old phone from overwriting newer data (412). |
| GET | `/images` | List image names |
| GET / PUT / DELETE | `/images/{name}` | One category image (raw JPEG) |

Login and register are limited to 10 attempts per minute per client.

## Run locally

```powershell
dotnet run --project server/TodoLists.Api --launch-profile http
```

Then open http://localhost:5141/swagger. In Development the API stores files in `server/TodoLists.Api/App_Data/`
(git ignores this folder), and the invite code is `dev-invite` (see `appsettings.Development.json`).

## Deploy to Cloud Run (in your Firebase project)

Firebase projects are Google Cloud projects, so the API runs on **Cloud Run** in the same project.
Cloud Run needs the project on the Blaze (pay as you go) plan. For two users the usage is far below
the free tier. Data is a few hundred KB. In a European region that costs well under one cent a month.

One-time setup. Install the [gcloud CLI](https://cloud.google.com/sdk/docs/install) first, then in PowerShell:

```powershell
$PROJECT = "your-firebase-project-id"
$REGION  = "europe-west1"
$BUCKET  = "$PROJECT-todolists-data"

gcloud auth login
gcloud config set project $PROJECT
gcloud services enable run.googleapis.com cloudbuild.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com storage.googleapis.com

# private bucket for the JSON files
gcloud storage buckets create "gs://$BUCKET" --location=$REGION --uniform-bucket-level-access --public-access-prevention

# secrets: a random signing key, and the invite code you will type in the app when creating the two accounts
$bytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$jwt = [Convert]::ToBase64String($bytes)
$jwt | gcloud secrets create todolists-jwt --data-file=-
"choose-an-invite-code" | gcloud secrets create todolists-invite --data-file=-

# a service account that may only touch this bucket and these secrets
gcloud iam service-accounts create todolists-api
$SA = "todolists-api@$PROJECT.iam.gserviceaccount.com"
gcloud storage buckets add-iam-policy-binding "gs://$BUCKET" --member="serviceAccount:$SA" --role=roles/storage.objectAdmin
gcloud secrets add-iam-policy-binding todolists-jwt    --member="serviceAccount:$SA" --role=roles/secretmanager.secretAccessor
gcloud secrets add-iam-policy-binding todolists-invite --member="serviceAccount:$SA" --role=roles/secretmanager.secretAccessor
```

Deploy (run this again after every server change):

```powershell
gcloud run deploy todolists-api --source server/TodoLists.Api --region $REGION `
  --allow-unauthenticated --service-account $SA --max-instances 1 --memory 512Mi `
  --set-env-vars "Storage__Bucket=$BUCKET" `
  --set-secrets "Auth__JwtSecret=todolists-jwt:latest,Auth__InviteCode=todolists-invite:latest"
```

`--allow-unauthenticated` only means the app can reach the API. Every data endpoint still needs a login token.
`--max-instances 1` keeps it to one server, which is all two users need.

The command prints the service URL (`https://todolists-api-....run.app`). Put it in `ApiUrl` in
`Services/CloudSync.cs` in the app and build the app again.

After both of you have created your accounts, you can close registration: add a new version of `todolists-invite` with a long random value nobody knows, then deploy again.
