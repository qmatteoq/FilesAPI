- [x] Verify that the copilot-instructions.md file in the .github directory is created. Confirmed file now exists at .github/copilot-instructions.md.

- [x] Clarify Project Requirements

Confirmed need for a .NET 10 minimal API that accepts binary file uploads, stores them under a `docs` folder, and publishes an OpenAPI description for Copilot Studio integration.

- [x] Scaffold the Project

Initialized a .NET 8 minimal Web API via `dotnet new webapi --framework net8.0 --use-controllers false --output . --force`.

- [x] Customize the Project

Replaced the sample weather endpoint with `/files` upload and download endpoints, including OpenAPI metadata that documents the multipart/form-data binary contract. Updated implementation to target .NET 10, persist files beneath the `docs` folder, and emit the active server URL in the OpenAPI document (respecting dev tunnel `X-Forwarded-*` headers).

- [x] Install Required Extensions

No additional extensions were requested for this workspace.

- [x] Compile the Project

`dotnet build` completed successfully with no warnings or errors.

- [x] Create and Run Task

Added `.vscode/tasks.json` with a `build FilesAPI` task that executes `dotnet build`, and confirmed it runs successfully.

- [ ] Launch the Project

Awaiting user confirmation before running `dotnet run` or attaching a debugger.

- [x] Ensure Documentation is Complete

Created README.md with usage instructions, refreshed FilesAPI.http samples, and removed the HTML comments from this checklist.

- Work through each checklist item systematically.
- Keep communication concise and focused.
- Follow development best practices.
