# FilesAPI

A minimal ASP.NET Core 10.0 API purpose-built for Copilot Studio agent testing. It accepts binary files through a single `/files` endpoint, persists each upload under a `docs` folder on disk, and exposes the metadata plus a download URL via OpenAPI.

## Prerequisites
- [.NET SDK 10.0](https://dotnet.microsoft.com/download)
- `curl` or any HTTP client capable of sending `multipart/form-data` requests (optional but recommended)

## Restore and Build
```bash
cd d:\src\samples\FilesAPI
dotnet restore
dotnet build
```

## Run the API
```bash
dotnet run
```
The app listens on the standard Kestrel URLs shown in the console output (by default `https://localhost:7110` and `http://localhost:5116`). Swagger UI is always enabled at `/swagger` and the OpenAPI document is available at `/swagger/v1/swagger.json` for Copilot Studio ingestion. The document’s `servers` entry is rewritten on each request so it always reports the current host name—ideal when exposing the API through a dev tunnel because the app honors `X-Forwarded-*` headers automatically.

## Upload a File
```bash
curl -k -X POST "https://localhost:7110/files" \
  -F "file=@sample.bin;type=application/octet-stream"
```
Use `-k` when targeting the development HTTPS endpoint so `curl` trusts the self-signed certificate that Kestrel generates automatically.
The response looks like:
```json
{
  "originalFileName": "sample.bin",
  "storedFileName": "sample-3a610e9a7ce2440dbf08181d6f247123.bin",
  "contentType": "application/octet-stream",
  "length": 128,
  "uploadedAtUtc": "2026-02-05T18:35:12.3456789+00:00",
  "downloadUrl": "https://localhost:7110/files/sample-3a610e9a7ce2440dbf08181d6f247123.bin"
}
```
Files are stored under the `docs` folder inside the project directory. A unique `storedFileName` ensures paths are sanitized and collision-free.

## Download a File
Use the `storedFileName` returned by the upload response:
```bash
curl -k -o downloaded.bin "https://localhost:7110/files/sample-3a610e9a7ce2440dbf08181d6f247123.bin"
```
Again, `-k` bypasses certificate validation for the development certificate only.

## Testing via `FilesAPI.http`
The `FilesAPI.http` scratch file contains sample upload and download requests that work with the VS Code REST Client. Update the boundary, file path, and `@StoredFileName` variable before sending the requests.

## Cleanup
Delete the `docs` directory to remove all stored files when they are no longer needed.
