# Deploying Tavlo (M1)

One Azure App Service (Linux) hosts the ASP.NET Core server and the built Angular app (`wwwroot`).
Game state lives in server memory, so M1 runs on **a single instance**. Scaling out needs Azure SignalR Service (later).

## One-time setup

1. Create the App Service (Linux, .NET 10 runtime). For example, with the Azure CLI:

   ```powershell
   az group create --name tavlo-rg --location eastus
   az appservice plan create --name tavlo-plan --resource-group tavlo-rg --is-linux --sku B1
   az webapp create --name <app-name> --resource-group tavlo-rg --plan tavlo-plan --runtime "DOTNETCORE:10.0"
   ```

2. Configure it. Web sockets **on**, HTTPS only, ARR affinity on:

   ```powershell
   az webapp config set --name <app-name> --resource-group tavlo-rg --web-sockets-enabled true
   az webapp update --name <app-name> --resource-group tavlo-rg --https-only true --client-affinity-enabled true
   ```

3. In GitHub → Settings → Secrets and variables → Actions:
   - Variable `AZURE_WEBAPP_NAME` = `<app-name>`
   - Secret `AZURE_WEBAPP_PUBLISH_PROFILE` = the XML from
     `az webapp deployment list-publishing-profiles --name <app-name> --resource-group tavlo-rg --xml`
     (basic-auth publishing must be enabled on the app for publish profiles to work)

4. Push to `main`. `.github/workflows/deploy.yml` tests everything, builds the web app into `wwwroot`,
   publishes the server and deploys it.

## Phone test (plan Task 10, Step 3)

Phones need HTTPS for the wake lock, so test on the deployed site, not over the local network.

- One iPhone (Safari) and one Android phone (Chrome) as guests, any device as host.
- Scan the QR code, play three rounds, lock one phone for 30 seconds mid-hand, then unlock it.
- Expected: the phone that was locked comes back to the same seat without re-entering a name.

## Local run

```powershell
cd web; npx ng build; cd ..
dotnet run --project src/Tavlo.Server
```

Then open http://localhost:5249. For live reload, run `npx ng serve` in `web` (it proxies `/hubs` to the server).
