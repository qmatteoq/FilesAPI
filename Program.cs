using Microsoft.AspNetCore.StaticFiles;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Files API",
        Version = "v1",
        Description = "Upload binary files for Copilot Studio agent testing."
    });
    options.DocumentFilter<FileUploadRequestBodyFilter>();
});

var app = builder.Build();

app.UseSwagger(options =>
{
    options.SerializeAsV2 = true;
    options.PreSerializeFilters.Add((swaggerDoc, httpReq) =>
    {
        // Honour X-Forwarded-* headers injected by dev tunnels / reverse proxies;
        // fall back to the raw request values when running locally.
        var scheme = httpReq.Headers.TryGetValue("X-Forwarded-Proto", out var proto) && proto.Count > 0
            ? proto[0]!
            : httpReq.Scheme;
        var host = httpReq.Headers.TryGetValue("X-Forwarded-Host", out var fwdHost) && fwdHost.Count > 0
            ? fwdHost[0]!
            : httpReq.Host.Value;
        var serverUrl = $"{scheme}://{host}";
        swaggerDoc.Servers = new List<OpenApiServer>
        {
            new()
            {
                Url = serverUrl,
                Description = "Active server for this instance"
            }
        };
    });
});
app.UseSwaggerUI();

// Diagnostic endpoint – hit /debug/headers through the tunnel to see
// exactly which scheme/host Kestrel receives from the proxy.
app.MapGet("/debug/headers", (HttpContext ctx) =>
{
    var dict = new Dictionary<string, string>();
    dict["Request.Scheme"] = ctx.Request.Scheme;
    dict["Request.Host"]   = ctx.Request.Host.Value;
    foreach (var header in ctx.Request.Headers.OrderBy(h => h.Key))
    {
        dict[header.Key] = header.Value.ToString();
    }
    return Results.Json(dict);
})
.ExcludeFromDescription();

app.UseHttpsRedirection();

app.MapPost("/files", async Task<IResult> (
    HttpContext http,
    IWebHostEnvironment env,
    LinkGenerator links,
    CancellationToken cancellationToken) =>
{
    // Accept the file as a base64-encoded string — either as raw text
    // in the body or wrapped in a JSON object { "fileContent": "...", "fileName": "..." }.
    string base64Content;
    string? suppliedFileName = null;

    var contentType = http.Request.ContentType ?? "";
    Console.WriteLine($"[FilesAPI] Content-Type: {contentType}");

    if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
    {
        // JSON body
        FileUploadRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<FileUploadRequest>(cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FilesAPI] JSON parse error: {ex.Message}");
            return Results.BadRequest(new ErrorResponse("Invalid JSON. Send { \"fileContent\": \"<base64>\", \"fileName\": \"optional.pdf\" }."));
        }

        if (request is null || string.IsNullOrWhiteSpace(request.FileContent))
        {
            return Results.BadRequest(new ErrorResponse("The 'fileContent' field (base64-encoded) is required."));
        }

        base64Content = request.FileContent;
        suppliedFileName = request.FileName;
        Console.WriteLine($"[FilesAPI] JSON path — fileName: {suppliedFileName}, base64 length: {base64Content.Length}");
    }
    else
    {
        // Raw base64 text body (e.g. Copilot Studio sending the string directly)
        using var reader = new StreamReader(http.Request.Body);
        base64Content = (await reader.ReadToEndAsync(cancellationToken)).Trim();

        Console.WriteLine($"[FilesAPI] Raw body path — base64 length: {base64Content.Length}, first 40 chars: {base64Content[..Math.Min(40, base64Content.Length)]}");

        if (string.IsNullOrWhiteSpace(base64Content))
        {
            return Results.BadRequest(new ErrorResponse("The request body is empty. Send a base64-encoded file."));
        }
    }

    byte[] bytes;
    try
    {
        bytes = Convert.FromBase64String(base64Content);
        Console.WriteLine($"[FilesAPI] Decoded {base64Content.Length} base64 chars → {bytes.Length} bytes");
    }
    catch (FormatException ex)
    {
        Console.WriteLine($"[FilesAPI] Base64 decode failed: {ex.Message}");
        return Results.BadRequest(new ErrorResponse("The 'fileContent' value is not valid base64."));
    }

    // Copilot Studio may double- (or even triple-) base64-encode the file.
    // Keep decoding while the result looks like base64 text.
    const int maxDecodeRounds = 5;
    int round = 1;
    while (round < maxDecodeRounds && Base64Helpers.LooksLikeBase64(bytes))
    {
        round++;
        var text = System.Text.Encoding.ASCII.GetString(bytes).Trim();
        try
        {
            bytes = Convert.FromBase64String(text);
            Console.WriteLine($"[FilesAPI] Re-decoded (round {round}): {text.Length} base64 chars → {bytes.Length} bytes");
        }
        catch (FormatException)
        {
            // Not valid base64 after all — keep the previous bytes.
            Console.WriteLine($"[FilesAPI] Round {round} failed — keeping previous decode.");
            break;
        }
    }

    if (bytes.Length == 0)
    {
        return Results.BadRequest(new ErrorResponse("The decoded file is empty."));
    }

    var docsRoot = Path.Combine(env.ContentRootPath, "docs");
    Directory.CreateDirectory(docsRoot);

    var originalName = string.IsNullOrWhiteSpace(suppliedFileName)
        ? "upload.bin"
        : Path.GetFileName(suppliedFileName);

    var baseName = Path.GetFileNameWithoutExtension(originalName);
    if (string.IsNullOrWhiteSpace(baseName))
    {
        baseName = "upload";
    }

    var fileExtension = Path.GetExtension(originalName);
    var storedFileName = $"{baseName}-{Guid.NewGuid():N}{fileExtension}";
    var storedPath = Path.Combine(docsRoot, storedFileName);

    await File.WriteAllBytesAsync(storedPath, bytes, cancellationToken);

    var downloadUri = links.GetUriByName(http, "DownloadFile", new { fileName = storedFileName });

    var response = new FileUploadResponse(
        OriginalFileName: originalName,
        StoredFileName: storedFileName,
        ContentType: "application/octet-stream",
        Length: bytes.Length,
        UploadedAtUtc: DateTimeOffset.UtcNow,
        DownloadUrl: downloadUri);

    return Results.Created(downloadUri ?? $"/files/{storedFileName}", response);
})
.Produces<FileUploadResponse>(StatusCodes.Status201Created)
.Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
.WithName("UploadFile")
.WithOpenApi(operation =>
{
    operation.Summary = "Uploads a single binary file.";
    operation.Description = "Send a JSON object with 'fileContent' (base64-encoded file) and an optional 'fileName'.";

    operation.Responses["201"] = new OpenApiResponse
    {
        Description = "File uploaded successfully."
    };

    operation.Responses["400"] = new OpenApiResponse
    {
        Description = "The request is invalid (missing or empty file)."
    };

    return operation;
});

app.MapGet("/files/{fileName}", (string fileName, IWebHostEnvironment env) =>
{
    var docsRoot = Path.Combine(env.ContentRootPath, "docs");
    var sanitized = Path.GetFileName(fileName);
    var fullPath = Path.Combine(docsRoot, sanitized);

    if (!System.IO.File.Exists(fullPath))
    {
        return Results.NotFound();
    }

    var provider = new FileExtensionContentTypeProvider();
    if (!provider.TryGetContentType(fullPath, out var contentType))
    {
        contentType = "application/octet-stream";
    }

    return Results.File(fullPath, contentType, sanitized);
})
.WithName("DownloadFile")
.WithOpenApi(operation =>
{
    operation.Summary = "Downloads a previously uploaded file.";
    operation.Description = "Use the server-generated file name returned by the upload endpoint.";
    return operation;
});

app.Run();

public record FileUploadRequest(string FileContent, string? FileName);

public record FileUploadResponse(
    string OriginalFileName,
    string StoredFileName,
    string ContentType,
    long Length,
    DateTimeOffset UploadedAtUtc,
    string? DownloadUrl);

public record ErrorResponse(string Message);

/// <summary>
/// Swashbuckle document filter that rewrites the UploadFile request body
/// so Power Platform sees the named "file" property it requires.
/// Runs after all other schema generators, preventing IFormFile from
/// overwriting our schema.
/// </summary>
public class FileUploadRequestBodyFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        if (swaggerDoc.Paths.TryGetValue("/files", out var pathItem)
            && pathItem.Operations.TryGetValue(OperationType.Post, out var postOp))
        {
            postOp.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content =
                {
                    ["application/json"] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = "object",
                            Properties =
                            {
                                ["fileContent"] = new OpenApiSchema
                                {
                                    Type = "string",
                                    Format = "byte",
                                    Description = "Base64-encoded file content."
                                },
                                ["fileName"] = new OpenApiSchema
                                {
                                    Type = "string",
                                    Description = "Optional original file name (e.g. report.pdf)."
                                }
                            },
                            Required = new HashSet<string> { "fileContent" }
                        }
                    }
                }
            };
        }
    }
}

/// <summary>
/// Helpers for base64 detection.
/// </summary>
internal static class Base64Helpers
{
    /// <summary>
    /// Returns true when the byte array looks like it contains only
    /// base64 characters (A-Z, a-z, 0-9, +, /, =, whitespace) and is
    /// long enough to be a meaningful base64 payload.
    /// </summary>
    public static bool LooksLikeBase64(byte[] data)
    {
        if (data.Length < 16) return false;
        int nonWhitespace = 0;
        foreach (var b in data)
        {
            if (b is ((byte)'\r') or ((byte)'\n') or ((byte)' ') or ((byte)'\t'))
                continue;
            nonWhitespace++;
            bool ok = b is (>= (byte)'A' and <= (byte)'Z')
                        or (>= (byte)'a' and <= (byte)'z')
                        or (>= (byte)'0' and <= (byte)'9')
                        or (byte)'+' or (byte)'/' or (byte)'=';
            if (!ok) return false;
        }
        return nonWhitespace >= 16;
    }
}