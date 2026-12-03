# flight-price-tracker

An ad-free flight price tracker. Sign in, track up to 5 routes, and see the daily lowest fare (and airline) trend over the last three weeks. Works on desktop and phone browsers.

## Architecture

GitHub Pages only hosts static files, so the .NET back end runs on Azure's free tiers.

```mermaid
flowchart LR
  B[Browser - PC/phone] -->|static site| GH[GitHub Pages<br/>web/ Vite + TypeScript]
  B -->|Microsoft sign-in| E[Microsoft Entra ID]
  B -->|Bearer token, REST| F[Azure Functions .NET 10<br/>api/]
  T[Timer trigger<br/>daily] --> F
  F -->|EF Core| D[(Azure SQL Database<br/>free offer)]
  F -->|daily search| S[SerpApi<br/>Google Flights]
```

| Piece | Tech | Free tier |
|---|---|---|
| Front end | Vite + TypeScript + Chart.js + MSAL | GitHub Pages |
| API + daily job | Azure Functions (isolated, .NET 10), Flex Consumption plan | Monthly free execution grant |
| Database | Azure SQL Database, serverless "free offer" | 100k vCore-seconds + 32 GB/month, auto-pauses |
| Sign-in | Microsoft Entra ID (any Microsoft account) | Free |
| Fare data | [SerpApi Google Flights API](https://serpapi.com/google-flights-api) | Free plan (limited searches/month) |

Notes:
- The Function App needs a storage account; expect a few cents per month at most.
- Each tracked route costs one SerpApi search per day (5 routes ≈ 150/month). Check the current SerpApi free-plan limit and set `AllowedEmails` so strangers can't use up your quota.
- Fare scraping sites directly breaks their terms and is brittle, so data comes through an API behind `IFlightPriceProvider`. Swap in another provider by implementing that interface.
- With no `SerpApiKey` configured, a fake provider generates random prices for local development.

## API

All endpoints require a Microsoft Entra bearer token.

| Method | Route | Description |
|---|---|---|
| GET | `/api/paths?days=21` | Your routes with daily lowest prices |
| POST | `/api/paths` | Add a route (max 5) and fetch its first price |
| DELETE | `/api/paths/{id}` | Delete a route and all its price history |

`DailyPriceCheck` runs on the `PriceCheckSchedule` NCRONTAB (default `0 0 11 * * *` = 11:00 UTC) and stores the lowest fare per route per day.

## Setup

### 1. Entra ID app registration (sign-in)
1. Azure portal → **Microsoft Entra ID → App registrations → New registration**.
   - Supported account types: **Accounts in any organizational directory and personal Microsoft accounts**.
   - Redirect URI: platform **Single-page application**, `https://<your-user>.github.io/flight-price-tracker/`. Also add `http://localhost:5173/flight-price-tracker/` for local dev.
2. **Expose an API** → set Application ID URI to `api://<client-id>` → add scope `access_as_user`.
3. **Manifest** → set `"requestedAccessTokenVersion": 2` (required for personal accounts).

### 2. Azure SQL Database (free offer)
1. Create an Azure SQL Database and click **Apply offer** for the free serverless offer.
2. Choose **Auto-pause the database until next month** when the free limit is reached so you're never billed.
3. Copy the ADO.NET connection string. Tables are created automatically on first start.

### 3. Azure Function App
1. Create a Function App: **Flex Consumption**, runtime **.NET 10 isolated**.
2. App settings:

   | Setting | Value |
   |---|---|
   | `SqlConnectionString` | connection string from step 2 |
   | `EntraClientId` | client id from step 1 |
   | `SerpApiKey` | your SerpApi key |
   | `Currency` | `USD` |
   | `PriceCheckSchedule` | `0 0 11 * * *` |
   | `AllowedEmails` | comma-separated Microsoft account emails allowed to use the app (empty = anyone) |

3. **CORS**: add `https://<your-user>.github.io`.
4. Allow Azure services through the SQL server firewall.

### 4. GitHub
- **Settings → Pages**: Source = **GitHub Actions**.
- **Settings → Secrets and variables → Actions**:
  - Variables: `ENTRA_CLIENT_ID`, `API_BASE_URL` (`https://<function-app>.azurewebsites.net/api`), `FUNCTION_APP_NAME`.
  - Secrets (for API deploy via OIDC): `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` from a separate app registration with a federated credential for this repo and the **Website Contributor** role on the Function App.

Pushing to `main` deploys whichever side changed. You can also deploy the API from VS Code with the Azure Functions extension.

## Local development

Requires .NET 10 SDK, Node.js 22+, [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) and Azurite (or a real storage connection string).

```powershell
# API (uses LocalDB by default; leave SerpApiKey empty for fake prices)
cd api/FlightPriceTracker.Api
copy local.settings.sample.json local.settings.json   # then fill in EntraClientId
func start

# Web
cd web
copy .env.example .env.local                           # then fill in values
npm install
npm run dev                                            # http://localhost:5173/flight-price-tracker/
```
