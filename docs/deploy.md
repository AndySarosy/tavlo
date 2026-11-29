# Deploying Tavlo (M1)

One Azure App Service (Linux) hosts the ASP.NET Core server and the built Angular app (`wwwroot`).
Game state lives in server memory, so M1 runs on **a single instance**. Scaling out needs Azure SignalR Service (later).

## Current deployment

| | |
|---|---|
| App | `tavlo-asa`, https://tavlo-asa.azurewebsites.net |
| Plan | `tavlo-plan`, Linux, **B1** (Basic), **West US 2** |
| Resource group | `tavlo-rg` (the group itself is in East US; its resources can be in any region) |
| Deploys from | `main`, via `.github/workflows/deploy.yml` |

## One-time setup

The commands below use the current names. For a new environment, change `tavlo-asa` to a name that is unique
across Azure (it becomes `<name>.azurewebsites.net`).

1. **Create the plan and app.** Pass `--location` on the plan; without it the request can land in a region
   with no quota (see Troubleshooting).

   ```powershell
   az group create --name tavlo-rg --location eastus
   az appservice plan create --name tavlo-plan --resource-group tavlo-rg --is-linux --sku B1 --location westus2
   az webapp create --name tavlo-asa --resource-group tavlo-rg --plan tavlo-plan --runtime "DOTNETCORE:10.0"
   ```

2. **Configure it.** Web sockets on (SignalR), Always On (otherwise an idle app is unloaded and every room is lost),
   HTTPS only (phones need it for the wake lock and secure storage), ARR affinity on:

   ```powershell
   az webapp config set --name tavlo-asa --resource-group tavlo-rg --web-sockets-enabled true --always-on true
   az webapp update --name tavlo-asa --resource-group tavlo-rg --https-only true --client-affinity-enabled true
   ```

3. **Check the runtime.** `az webapp create` sometimes leaves it blank; the app deploys but won't start.

   ```powershell
   az webapp config show --name tavlo-asa --resource-group tavlo-rg --query "{runtime:linuxFxVersion, webSockets:webSocketsEnabled, alwaysOn:alwaysOn}" -o table
   ```

   Expect `DOTNETCORE|10.0`, `True`, `True`. If the runtime is blank:

   ```powershell
   az webapp config set --name tavlo-asa --resource-group tavlo-rg --linux-fx-version "DOTNETCORE|10.0"
   ```

4. **Allow publish-profile deployment.** New apps have basic-auth publishing switched off, and the workflow needs it:

   ```powershell
   az resource update --resource-group tavlo-rg --name scm --namespace Microsoft.Web --resource-type basicPublishingCredentialsPolicies --parent sites/tavlo-asa --set properties.allow=true
   ```

5. **Give GitHub the credentials.** The publish profile contains a password, so copy it to the clipboard without
   printing it:

   ```powershell
   az webapp deployment list-publishing-profiles --name tavlo-asa --resource-group tavlo-rg --xml | Set-Clipboard
   ```

   In the repo: **Settings → Secrets and variables → Actions**.
   - **Secrets** tab → New repository secret: `AZURE_WEBAPP_PUBLISH_PROFILE`, paste the clipboard.
   - **Variables** tab → New repository variable: `AZURE_WEBAPP_NAME` = `tavlo-asa`.

   Then clear the clipboard: `Set-Clipboard -Value " "`.

6. **Deploy.** Merge to `main`. The workflow tests everything, builds the web app into `wwwroot`, publishes the
   server and deploys it. Pull requests run the build and tests only.

## Troubleshooting

**"Operation cannot be completed without additional quota … Current Limit (B1 App Service instances): 0".**
New subscriptions have App Service limits of 0 in some regions; waiting doesn't fix it. In order:

1. Make sure the CLI is on the right subscription (`az account show`) and that the plan command has `--location`.
2. Try another region (`westus2`, `centralus`, `eastus2`). West US 2 worked for this subscription when East US didn't.
3. Ask for more: https://aka.ms/azure-quota, Provider "App Service". If the automatic request is denied, open a
   support request: Issue type "Service and subscription limits (quotas)", Quota type "App Service".

Avoid the free F1 tier for real play: it allows only 5 WebSocket connections per instance, has no Always On,
and caps CPU per day.

**`az group create` fails with InvalidResourceGroupLocation.** The group already exists in another region.
Skip that command; the plan's `--location` decides where the app runs.

## Phone test (plan Task 10, Step 3)

Phones need HTTPS for the wake lock, so test on the deployed site, not over the local network.

- One iPhone (Safari) and one Android phone (Chrome) as guests, any device as host.
- Scan the QR code and play three rounds.
- Lock one phone for **3+ minutes** mid-hand, then unlock it. (SignalR's own retries give up after about
  45 seconds; a longer lock tests the app's re-attach path.)
- Expected: the phone that was locked comes back to the same seat without re-entering a name.

## Local run

```powershell
cd web; npx ng build; cd ..
dotnet run --project src/Tavlo.Server
```

Then open http://localhost:5249. For live reload, run `npx ng serve` in `web` (it proxies `/hubs` to the server).
