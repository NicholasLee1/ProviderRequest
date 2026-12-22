# Provider Request Form

A React/Vite form and .NET 8 API for Provider Access FHIR API requests. The form follows the provider request Word template. The backend validates the answers and writes the CSVs directly to a configured directory.

## Run locally

Install Node.js 22.12 or newer and the .NET 8 SDK. From the project root in PowerShell, install the frontend dependencies and start the API.

```powershell
npm.cmd ci
$providerCsv = Join-Path $env:TEMP 'ProviderRequestForm-Csv'
New-Item -ItemType Directory -Path $providerCsv -Force
$env:Csv__OutputDirectory = $providerCsv
$env:Csv__TimeZoneId = 'UTC'
dotnet run --project backend --urls http://127.0.0.1:5180
```

In a second PowerShell window, run `npm.cmd run dev` and open the URL Vite prints. Vite forwards form submissions to the local API.

## Publish and configure the share

From the project root, build the frontend and publish the API. The published package contains both.

```powershell
npm.cmd ci
npm.cmd run build
dotnet publish backend -c Release -o publish
```

On the server, set these environment variables for the application's process.

| Setting | Example | Purpose |
| --- | --- | --- |
| `Csv__OutputDirectory` | `\\fileserver\sharedrive\ProviderRequests` | Absolute path to the existing private shared folder. Use a UNC path on Windows. |
| `Csv__TimeZoneId` | `Eastern Standard Time` | Business time zone that defines when a new file date begins. The default is UTC. |

Give the account running the application permission to create, rename, replace, and delete files in the destination folder. On Windows, check both share and folder permissions. Keep the folder outside the published application directory and limit read access to the staff who process requests.

Run `dotnet ProviderRequestForm.dll` from the publish directory under your HTTPS web host or reverse proxy. The published application serves the form and accepts submissions on the same origin. Verify a test submission and a same-day replacement on the configured share before collecting real requests. Use test data for this check.

## CSV layout

Each accepted submission is stored as `Provider_{NPI}_Request_{YYYY-MM-DD}.csv`. Dates use the configured business time zone and are independent of the signature date entered on the form.

The CSV has a UTF-8 header and one record. Column names are the field IDs in `shared/form.json`. Inapplicable conditional fields are blank. Multiple selections appear in template order, separated by ` | `. When a value begins with a spreadsheet formula prefix, CSV export adds a leading apostrophe so spreadsheet software can treat the value as text. Import identifiers such as TIN and ZIP code as text to preserve leading zeroes.

The API checks NPI format and check digit. Staff review whether the submitted NPI belongs to the requesting organization. The most recent successful submission for an NPI and date replaces the existing file. The app writes a temporary file in the same folder and publishes it after the write completes.
