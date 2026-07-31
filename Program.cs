using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Linq;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddLogging();
builder.Services.AddSingleton<AiMigrationEngine>();

var app = builder.Build();

// Startup-time Gemini settings validation
{
    var apiKey = app.Configuration["GeminiSettings:ApiKey"];
    var apiUrl = app.Configuration["GeminiSettings:ApiUrl"];
    var model = app.Configuration["GeminiSettings:Model"] ?? "(not set)";

    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiUrl))
    {
        logger.LogError("API configuration is invalid. Please set GeminiSettings:ApiKey and GeminiSettings:ApiUrl in configuration. The AI calls will be skipped until corrected.");
    }
    else if (apiUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase) && apiUrl.Contains("/openai/", StringComparison.OrdinalIgnoreCase))
    {
        logger.LogError("ApiUrl configuration appears incorrect: it mixes Google Generative Language host with an OpenAI-style path. Run 'dotnet add package' or update appsettings.json with correct endpoint.");
    }
    else
    {
        logger.LogInformation("API settings appear configured. Model: {model}", model);
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseHttpsRedirection();

// API Endpoint to process .zip archives with Pre-Checks, Live Logs, and Verification
app.MapPost("/api/migration/process-solution", async (
    IFormFile zipFile,
    [FromQuery] bool autoRepair,
    [FromServices] AiMigrationEngine engine) =>
{
    if (zipFile == null || zipFile.Length == 0 || !zipFile.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "Please upload a valid .zip file containing your solution." });
    }

    string sessionFolder = Path.Combine(Path.GetTempPath(), "AiMigration_" + Guid.NewGuid().ToString("N"));
    string extractPath = Path.Combine(sessionFolder, "extracted");
    string outputZipPath = Path.Combine(sessionFolder, "migrated_solution.zip");

    try
    {
        Directory.CreateDirectory(extractPath);

        // 1. Extract uploaded Zip
        string uploadedZipPath = Path.Combine(sessionFolder, zipFile.FileName);
        using (var stream = new FileStream(uploadedZipPath, FileMode.Create))
        {
            await zipFile.CopyToAsync(stream);
        }

        ZipFile.ExtractToDirectory(uploadedZipPath, extractPath);

        // 2. Pre-Migration Verification Check
        var preCheck = await engine.ValidateOriginalProjectAsync(extractPath, autoRepair);
        if (!preCheck.BuildSucceeded && !autoRepair)
        {
            Directory.Delete(sessionFolder, true);
            return Results.BadRequest(new
            {
                error = "Pre-Migration Check Failed!",
                details = preCheck.Message,
                suggestion = "The uploaded project does not compile. Enable 'Auto-Repair' or upload a working version."
            });
        }

        // 3. Execute Full AI Migration Pipeline
        var report = await engine.ExecutePipelineAsync(extractPath);
        report.PreMigrationMessage = preCheck.Message;
        report.OriginalBuildSucceeded = preCheck.BuildSucceeded;
        report.OriginalTestsSucceeded = preCheck.TestsSucceeded;

        // 4. Save Migration Summary Report inside the Zip
        string reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(extractPath, "MigrationSummaryReport.json"), reportJson);

        // 5. Package output Zip
        ZipFile.CreateFromDirectory(extractPath, outputZipPath);

        byte[] zipBytes = await File.ReadAllBytesAsync(outputZipPath);
        Directory.Delete(sessionFolder, true);

        return Results.File(zipBytes, "application/zip", $"Migrated_{Path.GetFileNameWithoutExtension(zipFile.FileName)}.zip");
    }
    catch (Exception ex)
    {
        if (Directory.Exists(sessionFolder)) Directory.Delete(sessionFolder, true);
        return Results.Problem($"Migration failed: {ex.Message}");
    }
})
.DisableAntiforgery();

// Endpoint to process a local repository path in-place (no zip upload)
app.MapPost("/api/migration/process-repo", async (
    [FromBody] RepoRequest req,
    [FromQuery] bool autoRepair,
    [FromServices] AiMigrationEngine engine) =>
{
    if (req == null || string.IsNullOrWhiteSpace(req.RepoPath))
    {
        return Results.BadRequest(new { error = "Please provide a valid repository path in the request body." });
    }

    string repoPath = req.RepoPath.Trim();

    if (!Directory.Exists(repoPath))
    {
        return Results.BadRequest(new { error = "Specified repository path does not exist on the server." });
    }

    try
    {
        // 1. Pre-Migration Verification Check
        var preCheck = await engine.ValidateOriginalProjectAsync(repoPath, autoRepair);
        if (!preCheck.BuildSucceeded && !autoRepair)
        {
            return Results.BadRequest(new
            {
                error = "Pre-Migration Check Failed!",
                details = preCheck.Message,
                suggestion = "The repository does not build. Enable 'autoRepair' or fix the repository before migration."
            });
        }

        // 2. Execute Full AI Migration Pipeline in-place
        var report = await engine.ExecutePipelineAsync(repoPath);
        report.PreMigrationMessage = preCheck.Message;
        report.OriginalBuildSucceeded = preCheck.BuildSucceeded;
        report.OriginalTestsSucceeded = preCheck.TestsSucceeded;

        // 3. Save Migration Summary Report inside the repo root for traceability
        string reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(repoPath, "MigrationSummaryReport.json"), reportJson);

        return Results.Ok(report);
    }
    catch (Exception ex)
    {
        return Results.Problem($"Migration failed: {ex.Message}");
    }
})
.DisableAntiforgery();

// Automatically Launch Browser on Application Startup
app.Lifetime.ApplicationStarted.Register(() =>
{
    var addresses = app.Urls;
    string targetUrl = addresses.FirstOrDefault(u => u.StartsWith("https")) ?? addresses.FirstOrDefault() ?? "https://localhost:5281";
    OpenBrowser(targetUrl + "/index.html");
});

app.Run();

// Helper method to automatically launch default web browser across platforms
static void OpenBrowser(string url)
{
    try
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            Process.Start("xdg-open", url);
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", url);
        }
    }
    catch
    {
        // Fail-safe if browser cannot auto-open
    }
}

#region Core Engine Services

public class AiMigrationEngine
{
    private readonly string _apiKey;
    private readonly string _apiUrl;
    private readonly string _model;
    private readonly string _fallbackModel;
    private readonly bool _geminiConfigValid;
    private readonly string _geminiConfigValidationMessage = string.Empty;

    public AiMigrationEngine(IConfiguration configuration)
    {
        _apiKey = configuration["GeminiSettings:ApiKey"]!;
        _apiUrl = configuration["GeminiSettings:ApiUrl"]!;
        _model = configuration["GeminiSettings:Model"] ?? "gemini-2.5-flash";
        _fallbackModel = configuration["GeminiSettings:FallbackModel"] ?? string.Empty;
        // Validate Gemini settings early to avoid repeated 404s at runtime
        (_geminiConfigValid, _geminiConfigValidationMessage) = ValidateGeminiSettings(_apiKey, _apiUrl, _model);
    }

    private static (bool valid, string message) ValidateGeminiSettings(string? apiKey, string? apiUrl, string? model)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "API key is missing or empty. Set GeminiSettings:ApiKey in appsettings.json or environment variables.");

        if (string.IsNullOrWhiteSpace(apiUrl))
            return (false, "ApiUrl is missing. Set GeminiSettings:ApiUrl in appsettings.json or environment variables.");

        // Basic model validation (non-empty)
        if (string.IsNullOrWhiteSpace(model))
            return (false, "Model is not configured. Set GeminiSettings:Model in configuration.");

        // Detect and validate provider type based on URL
        bool isGoogleGenerativeLanguage = apiUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);
        bool isOpenAiStyle = apiUrl.Contains("openai.com", StringComparison.OrdinalIgnoreCase) || apiUrl.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase);

        if (isGoogleGenerativeLanguage)
        {
            // Validate Google Generative Language format
            // Correct format: https://generativelanguage.googleapis.com/v1/models/{model}:generateContent
            if (!apiUrl.Contains(":generateContent", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Google Generative Language ApiUrl format is incorrect. Expected format: https://generativelanguage.googleapis.com/v1/models/{model}:generateContent");
            }
            if (apiUrl.Contains("/openai/", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "ApiUrl contains '/openai/' path which is not compatible with Google Generative Language API. Use correct format: https://generativelanguage.googleapis.com/v1/models/{model}:generateContent");
            }
        }
        else if (isOpenAiStyle)
        {
            // Validate OpenAI format
            if (!apiUrl.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "OpenAI-compatible ApiUrl format is incorrect. Expected format: https://api.openai.com/v1/chat/completions");
            }
        }

        return (true, string.Empty);
    }

    // Detect API provider type from URL
    private static string DetectApiProvider(string apiUrl)
    {
        if (apiUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase))
            return "GoogleGenerativeLanguage";
        if (apiUrl.Contains("openai.com", StringComparison.OrdinalIgnoreCase))
            return "OpenAI";
        return "Unknown";
    }

    public async Task<PreMigrationCheckResult> ValidateOriginalProjectAsync(string extractPath, bool allowAiPreRepair)
    {
        var result = new PreMigrationCheckResult();
        var tempReport = new MigrationReport();

        // Prefer a solution file, otherwise a project file, otherwise directory
        string[] slnFiles = Directory.GetFiles(extractPath, "*.sln", SearchOption.AllDirectories);
        string[] csprojFiles = Directory.GetFiles(extractPath, "*.csproj", SearchOption.AllDirectories);
        string projectEntry = slnFiles.Length > 0 ? slnFiles[0] : (csprojFiles.Length > 0 ? csprojFiles[0] : extractPath);

        bool restoreOk = RunDotnetCommand("restore", projectEntry, extractPath, tempReport);
        bool buildOk = RunDotnetCommand("build --no-restore", projectEntry, extractPath, tempReport);

        if (buildOk)
        {
            bool testOk = RunDotnetCommand("test --no-build", projectEntry, extractPath, tempReport);
            result.BuildSucceeded = true;
            result.TestsSucceeded = testOk;
            result.Message = testOk
                ? "✅ Original project built and passed all existing tests!"
                : "⚠️ Original project built, but existing unit tests failed.";
            return result;
        }

        result.BuildSucceeded = false;
        if (!allowAiPreRepair)
        {
            result.Message = "❌ Original uploaded project failed to build before migration.";
            return result;
        }

        result.Message = "🔧 AI Pre-Repair activated. Proceeding with migration auto-fixes...";
        return result;
    }

    public async Task<MigrationReport> ExecutePipelineAsync(string targetDirectory)
    {
        var report = new MigrationReport();

        LogProgress(report, "🔍 Detecting solution structure...");
        string[] slnFiles = Directory.GetFiles(targetDirectory, "*.sln", SearchOption.AllDirectories);
        string[] csprojFiles = Directory.GetFiles(targetDirectory, "*.csproj", SearchOption.AllDirectories);
        string projectEntryPath = slnFiles.Length > 0 ? slnFiles[0] : (csprojFiles.Length > 0 ? csprojFiles[0] : targetDirectory);
        report.SolutionDetected = slnFiles.Length > 0 ? Path.GetFileName(slnFiles[0]) : "No .sln found (Directory Mode)";
        report.TotalProjectsFound = csprojFiles.Length;

        // 1. Upgrade XML Configuration Files (.csproj, .props, .targets) 100% WITH AI
        LogProgress(report, "⚡ Modernizing project frameworks & package versions (.csproj, .props) via AI...");
        var configFiles = EnumerateRepositoryFiles(targetDirectory)
            .Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".props", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".targets", StringComparison.OrdinalIgnoreCase));

        foreach (var file in configFiles)
        {
            string fileName = Path.GetFileName(file);
            string originalXml = await File.ReadAllTextAsync(file);

            if (string.IsNullOrWhiteSpace(originalXml)) continue;

            LogProgress(report, $"⏳ Requesting AI transformation for XML config: {fileName}");
            var (upgradedXml, errorMessage) = await TransformXmlWithAiAsync(originalXml, fileName);

            if (errorMessage == null)
            {
                await File.WriteAllTextAsync(file, upgradedXml);
                report.UpdatedProjects.Add(fileName);
                LogProgress(report, $"✅ Successfully updated '{fileName}' via AI.");
            }
            else
            {
                var failure = new FileFailureDetail
                {
                    FileName = fileName,
                    FilePath = file,
                    FailureReason = errorMessage,
                    ActionRequired = "Check API key, quota limits, or inspect XML configuration manually."
                };

                lock (report.FailedFiles)
                {
                    report.FailedFiles.Add(failure);
                }

                LogProgress(report, $"❌ AI FAILED to update '{fileName}'. Reason: {errorMessage}");
            }
        }

        // 2. Upgrade CI/CD Pipelines (.yml / .yaml)
        LogProgress(report, "📄 Upgrading CI/CD workflows (.yml) to .NET 10 SDK...");
        var yamlFiles = EnumerateRepositoryFiles(targetDirectory)
            .Where(f => f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase));

        foreach (var yamlFile in yamlFiles)
        {
            bool updated = await UpgradeYamlFileAsync(yamlFile, "10.0.x");
            if (updated) report.UpdatedProjects.Add(Path.GetFileName(yamlFile) + " (CI/CD Pipeline)");
        }

        // 3. Refactor C# Code 100% WITH AI
        LogProgress(report, "🧠 Refactoring C# source files with AI...");
        var tasks = EnumerateRepositoryFiles(targetDirectory)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(async file =>
            {
                string fileName = Path.GetFileName(file);
                string originalCode = await File.ReadAllTextAsync(file);
                if (string.IsNullOrWhiteSpace(originalCode)) return;

                var (upgradedCode, errorMessage) = await TransformCodeWithAiAsync(originalCode, fileName);

                if (errorMessage == null)
                {
                    await File.WriteAllTextAsync(file, upgradedCode);
                    lock (report.ProcessedSourceFiles)
                    {
                        report.ProcessedSourceFiles.Add(fileName);
                    }
                    LogProgress(report, $"✅ Refactored '{fileName}' via AI.");
                }
                else
                {
                    var failure = new FileFailureDetail
                    {
                        FileName = fileName,
                        FilePath = file,
                        FailureReason = errorMessage,
                        ActionRequired = "File was left unchanged. Verify API availability or refactor manually."
                    };

                    lock (report.FailedFiles)
                    {
                        report.FailedFiles.Add(failure);
                    }

                    LogProgress(report, $"❌ AI FAILED to refactor '{fileName}'. Reason: {errorMessage}");
                }
            });

        await Task.WhenAll(tasks);

        // 4. Final dotnet restore
        LogProgress(report, "⚙️ Executing final 'dotnet restore'...");
        bool finalRestoreOk = RunDotnetCommand("restore", projectEntryPath, targetDirectory, report);
        report.FinalRestoreSucceeded = finalRestoreOk;

        // 5. Final dotnet build for .NET 10
        LogProgress(report, "🔨 Executing final 'dotnet build' against .NET 10...");
        bool finalBuildOk = RunDotnetCommand("build --no-restore", projectEntryPath, targetDirectory, report);
        report.FinalBuildSucceeded = finalBuildOk;

        // 6. Final dotnet test (if build succeeded)
        if (finalBuildOk)
        {
            LogProgress(report, "🧪 Running post-migration unit tests...");
            bool finalTestOk = RunDotnetCommand("test --no-build", projectEntryPath, targetDirectory, report);
            report.FinalTestsSucceeded = finalTestOk;
        }

        report.IsFullyConvertedAndVerified = report.FinalBuildSucceeded && report.FinalTestsSucceeded;

        if (report.IsFullyConvertedAndVerified)
        {
            report.ConversionSummary = $"✅ Application built on .NET 10 with {report.FailedFiles.Count} warnings/unprocessed files. (Review summary report).";
        }
        else if (report.FinalBuildSucceeded)
        {
            report.ConversionSummary = $"⚠️ Conversion finished, but tests failed. ({report.FailedFiles.Count} unprocessed file errors).";
        }
        else
        {
            report.ConversionSummary = $"⚠️ Conversion finished, but build failed with {report.FailedFiles.Count} unprocessed file errors.";
        }

        LogProgress(report, report.ConversionSummary);
        return report;
    }

    private async Task<(string Content, string? ErrorMessage)> TransformXmlWithAiAsync(string originalXml, string fileName)
    {
        if (!_geminiConfigValid)
        {
            return (originalXml, $"Invalid Gemini configuration: {_geminiConfigValidationMessage}");
        }

        int maxRetries = 3;
        string modelToUse = _model;
        string apiProvider = DetectApiProvider(_apiUrl);

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromMinutes(3);

                string prompt = $"""
                You are an expert .NET modernizer upgrading project files to .NET 10.
                Update the following XML project configuration file ('{fileName}'):

                RULES:
                1. Set `<TargetFramework>` to `net10.0`.
                2. Upgrade all version variables in `<PropertyGroup>` (such as `AspNetVersion`, `EntityFramworkCoreVersion`, `SystemExtensionVersion`, `VSCodeGeneratorVersion`) to `10.0.0`.
                3. Upgrade all `<PackageVersion>` and `<PackageReference>` items to their latest .NET 10 compatible versions.
                4. REMOVE obsolete ASP.NET packages like `Microsoft.AspNetCore.Mvc` or obsolete framework references.
                5. Return ONLY valid XML content. Do not include markdown fences (```` ```xml) or explanations.

                Original Content:
                {originalXml}
                """;

                string responseString;

                if (apiProvider == "GoogleGenerativeLanguage")
                {
                    // Google Generative Language API format
                    var googleRequest = new GoogleGenerativeLanguageRequest
                    {
                        contents = new List<GoogleContent>
                        {
                            new GoogleContent
                            {
                                role = "user",
                                parts = new List<GooglePart>
                                {
                                    new GooglePart { text = prompt }
                                }
                            }
                        },
                        generationConfig = new GoogleGenerationConfig
                        {
                            temperature = 0.1f,
                            maxOutputTokens = 4096
                        }
                    };

                    string jsonPayload = JsonSerializer.Serialize(googleRequest);
                    var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                    // Append API key to URL
                    string urlWithKey = _apiUrl.Contains("?") ? $"{_apiUrl}&key={_apiKey}" : $"{_apiUrl}?key={_apiKey}";
                    var response = await client.PostAsync(urlWithKey, content);
                    responseString = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {
                        // Use helper method to parse Google response with better error handling
                        var (aiResult, parseError) = ParseGoogleResponse(responseString);
                        if (parseError != null)
                        {
                            if (attempt == maxRetries)
                                return (originalXml, parseError);
                            await Task.Delay(2000);
                            continue;
                        }

                        if (aiResult != null)
                        {
                            return (CleanMarkdownCode(aiResult), null);
                        }
                    }
                    else
                    {
                        // Google API returned an error response (even with non-2xx status)
                        var (_, apiError) = ParseGoogleResponse(responseString);
                        if (apiError != null && attempt == maxRetries)
                            return (originalXml, apiError);
                    }

                    // Handle HTTP errors
                    if ((int)response.StatusCode == 429)
                    {
                        TimeSpan delay = TimeSpan.FromSeconds(Math.Pow(2, attempt) * 2);
                        await Task.Delay(delay);
                        continue;
                    }

                    if (attempt == maxRetries)
                    {
                        return (originalXml, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                    }
                }
                else
                {
                    // OpenAI-compatible API format (fallback)
                    var openaiRequest = new
                    {
                        model = modelToUse,
                        messages = new[] { new { role = "user", content = prompt } },
                        temperature = 0.1
                    };

                    string jsonPayload = JsonSerializer.Serialize(openaiRequest);
                    var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                    client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);

                    var response = await client.PostAsync(_apiUrl, content);
                    responseString = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(responseString);
                        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                            choices.GetArrayLength() > 0 &&
                            choices[0].TryGetProperty("message", out var message) &&
                            message.TryGetProperty("content", out var contentProp))
                        {
                            string aiResult = contentProp.GetString() ?? originalXml;
                            return (CleanMarkdownCode(aiResult), null);
                        }
                    }

                    if ((int)response.StatusCode == 429)
                    {
                        TimeSpan delay = TimeSpan.FromSeconds(Math.Pow(2, attempt) * 2);
                        await Task.Delay(delay);
                        continue;
                    }

                    if (attempt == maxRetries)
                    {
                        return (originalXml, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                    }
                }
            }
            catch (Exception ex)
            {
                if (attempt == maxRetries)
                {
                    // Provide better error context
                    string errorContext = $"Exception after {maxRetries} attempt(s): {ex.Message}";
                    if (ex.InnerException != null)
                        errorContext += $" | Inner: {ex.InnerException.Message}";
                    return (originalXml, errorContext);
                }
            }

            await Task.Delay(2000);
        }

        return (originalXml, "Unknown error during AI XML processing.");
    }

    private async Task<(string Content, string? ErrorMessage)> TransformCodeWithAiAsync(string legacyCode, string fileName)
    {
        if (!_geminiConfigValid)
        {
            return (legacyCode, $"Invalid Gemini configuration: {_geminiConfigValidationMessage}");
        }

        int maxRetries = 3;
        string modelToUse = _model;
        string apiProvider = DetectApiProvider(_apiUrl);

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromMinutes(5);

                string prompt = $"""
                You are an expert enterprise .NET solution modernization engine.
                Convert the following legacy C# code from file '{fileName}' into modern .NET 10 / C# 12+ code.

                REFACTORING GUIDELINES:
                1. Target Framework: .NET 10 / C# 12+.
                2. Framework Upgrades:
                   - Convert legacy ASP.NET / Web API controllers or handlers to modern ASP.NET Core / Minimal APIs where applicable.
                   - Replace legacy namespaces (e.g., System.Web, Newtonsoft.Json) with modern equivalents (e.g., Microsoft.AspNetCore, System.Text.Json).
                   - Update Entity Framework legacy patterns to modern Entity Framework Core 10 conventions.
                3. Code Quality & Syntax Modernization:
                   - Use modern C# features like primary constructors, pattern matching, file-scoped namespaces, and nullable reference types where appropriate.
                   - Maintain all public method contracts, API routes, model structures, and business logic intact.
                4. Output Format:
                   - Return ONLY executable, valid C# source code.
                   - DO NOT include markdown code blocks (like ```` ```csharp), explanation text, or comments outside the code.

                Source Code:
                {legacyCode}
                """;

                string responseString;

                if (apiProvider == "GoogleGenerativeLanguage")
                {
                    var googleRequest = new GoogleGenerativeLanguageRequest
                    {
                        contents = new List<GoogleContent>
                        {
                            new GoogleContent
                            {
                                role = "user",
                                parts = new List<GooglePart> { new GooglePart { text = prompt } }
                            }
                        },
                        generationConfig = new GoogleGenerationConfig
                        {
                            temperature = 0.1f,
                            maxOutputTokens = 8192
                        }
                    };

                    string jsonPayload = JsonSerializer.Serialize(googleRequest);
                    var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                    string urlWithKey = _apiUrl.Contains("?") ? $"{_apiUrl}&key={_apiKey}" : $"{_apiUrl}?key={_apiKey}";
                    var response = await client.PostAsync(urlWithKey, content);
                    responseString = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {
                        // Use helper method to parse Google response with better error handling
                        var (aiResult, parseError) = ParseGoogleResponse(responseString);
                        if (parseError != null)
                        {
                            if (attempt == maxRetries)
                                return (legacyCode, parseError);
                            await Task.Delay(2000);
                            continue;
                        }

                        if (aiResult != null)
                        {
                            return (CleanMarkdownCode(aiResult), null);
                        }
                    }
                    else
                    {
                        // Google API returned an error response (even with non-2xx status)
                        var (_, apiError) = ParseGoogleResponse(responseString);
                        if (apiError != null && attempt == maxRetries)
                            return (legacyCode, apiError);
                    }

                    if ((int)response.StatusCode == 429)
                    {
                        TimeSpan delay = TimeSpan.FromSeconds(Math.Pow(2, attempt) * 2);
                        await Task.Delay(delay);
                        continue;
                    }

                    if (attempt == maxRetries)
                    {
                        return (legacyCode, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                    }
                }
                else
                {
                    var openaiRequest = new
                    {
                        model = modelToUse,
                        messages = new[] { new { role = "user", content = prompt } },
                        temperature = 0.1
                    };

                    string jsonPayload = JsonSerializer.Serialize(openaiRequest);
                    var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                    client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);

                    var response = await client.PostAsync(_apiUrl, content);
                    responseString = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(responseString);
                        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                            choices.GetArrayLength() > 0 &&
                            choices[0].TryGetProperty("message", out var message) &&
                            message.TryGetProperty("content", out var contentProp))
                        {
                            string transformedCode = contentProp.GetString() ?? legacyCode;
                            return (CleanMarkdownCode(transformedCode), null);
                        }
                    }

                    if ((int)response.StatusCode == 429)
                    {
                        TimeSpan delay = TimeSpan.FromSeconds(Math.Pow(2, attempt) * 2);
                        await Task.Delay(delay);
                        continue;
                    }

                    if (attempt == maxRetries)
                    {
                        return (legacyCode, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                    }
                }
            }
            catch (Exception ex)
            {
                if (attempt == maxRetries)
                {
                    // Provide better error context
                    string errorContext = $"Exception after {maxRetries} attempt(s): {ex.Message}";
                    if (ex.InnerException != null)
                        errorContext += $" | Inner: {ex.InnerException.Message}";
                    return (legacyCode, errorContext);
                }
            }

            await Task.Delay(2000);
        }

        return (legacyCode, "Unknown error during AI code processing.");
    }

    private async Task<bool> UpgradeYamlFileAsync(string filePath, string targetSdkVersion)
    {
        try
        {
            string content = await File.ReadAllTextAsync(filePath);
            string updatedContent = System.Text.RegularExpressions.Regex.Replace(
                content,
                @"dotnet-version:\s*['\""‟]?[0-9]+\.[0-9]+(\.[x0-9]+)?['\""‟]?",
                $"dotnet-version: '{targetSdkVersion}'",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            );

            if (content != updatedContent)
            {
                await File.WriteAllTextAsync(filePath, updatedContent);
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private bool RunDotnetCommand(string command, string targetPath, string workingDirectory, MigrationReport report)
    {
        try
        {
            var processInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            // Build argument list safely: command, target path, then any additional flags
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                processInfo.ArgumentList.Add(p);
            }
            if (!string.IsNullOrWhiteSpace(targetPath)) processInfo.ArgumentList.Add(targetPath);

            using var process = Process.Start(processInfo);
            if (process == null)
            {
                LogProgress(report, $"❌ Failed to start process: dotnet {command}");
                return false;
            }

            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();

            bool completedInTime = process.WaitForExit(45000);

            if (!completedInTime)
            {
                process.Kill(true);
                LogProgress(report, $"❌ Command 'dotnet {command}' timed out after 45 seconds.");
                return false;
            }

            if (!string.IsNullOrWhiteSpace(output))
            {
                var firstLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                LogProgress(report, $"[CLI Output]: {firstLine.Trim()}");
            }

            if (!string.IsNullOrWhiteSpace(error))
            {
                var firstLine = error.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                LogProgress(report, $"[CLI Error]: {firstLine.Trim()}");
            }

            bool success = process.ExitCode == 0;
            LogProgress(report, success
                ? $"✅ 'dotnet {command}' completed successfully with Exit Code 0."
                : $"❌ 'dotnet {command}' failed with Exit Code {process.ExitCode}.");

            return success;
        }
        catch (Exception ex)
        {
            LogProgress(report, $"❌ Exception executing 'dotnet {command}': {ex.Message}");
            Console.WriteLine($"[dotnet exception]: {ex}");
            return false;
        }
    }

    private void LogProgress(MigrationReport report, string message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss");
        lock (report.LiveLogs)
        {
            report.LiveLogs.Add($"[{timestamp}] {message}");
        }
    }

    private string CleanMarkdownCode(string code)
    {
        if (code.StartsWith("```xml")) code = code.Replace("```xml", "");
        if (code.StartsWith("```csharp")) code = code.Replace("```csharp", "");
        if (code.StartsWith("```")) code = code.Replace("```", "");
        if (code.EndsWith("```")) code = code[..^3];
        return code.Trim();
    }

    // Parse Google Generative Language API response with better error handling
    private (string? text, string? error) ParseGoogleResponse(string responseJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseJson);
            var root = doc.RootElement;

            // Check for API error response
            if (root.TryGetProperty("error", out var errorObj))
            {
                if (errorObj.TryGetProperty("message", out var errorMsg))
                {
                    return (null, $"Google API Error: {errorMsg.GetString()}");
                }
                return (null, "Google API returned an error");
            }

            // Parse success response
            if (root.TryGetProperty("candidates", out var candidates) &&
                candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var contentObj) &&
                contentObj.TryGetProperty("parts", out var parts) &&
                parts.GetArrayLength() > 0 &&
                parts[0].TryGetProperty("text", out var textProp))
            {
                return (textProp.GetString(), null);
            }

            return (null, "Google API response structure unexpected (no candidates/content/parts)");
        }
        catch (JsonException jex)
        {
            return (null, $"Failed to parse Google API response: {jex.Message}");
        }
    }

    // Enumerate files while skipping generated and irrelevant folders/files
    private static IEnumerable<string> EnumerateRepositoryFiles(string root)
    {
        var ignoreFolders = new[] { "\\bin\\", "\\obj\\", "\\.vs\\", "\\packages\\", "\\node_modules\\", "\\.git\\" };
        var ignoreFilePatterns = new[] {
            ".nuget.g.props",
            ".nuget.g.targets",
            ".AssemblyInfo.cs",
            ".cache",
            ".dll",
            ".exe",
            ".pdb"
        };

        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(dir);
            }
            catch
            {
                continue;
            }

            foreach (var sd in subDirs)
            {
                if (ignoreFolders.Any(f => sd.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                pending.Push(sd);
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(dir);
            }
            catch
            {
                continue;
            }

            foreach (var f in files)
            {
                if (ignoreFilePatterns.Any(p => f.EndsWith(p, StringComparison.OrdinalIgnoreCase))) continue;
                yield return f;
            }
        }
    }
}

public record RepoRequest(string RepoPath);

public class PreMigrationCheckResult
{
    public bool BuildSucceeded { get; set; }
    public bool TestsSucceeded { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class MigrationReport
{
    public string SolutionDetected { get; set; } = string.Empty;
    public int TotalProjectsFound { get; set; }

    public bool OriginalBuildSucceeded { get; set; }
    public bool OriginalTestsSucceeded { get; set; }
    public string PreMigrationMessage { get; set; } = string.Empty;

    public bool FinalRestoreSucceeded { get; set; }
    public bool FinalBuildSucceeded { get; set; }
    public bool FinalTestsSucceeded { get; set; }

    public bool IsFullyConvertedAndVerified { get; set; }
    public string ConversionSummary { get; set; } = string.Empty;

    public List<string> UpdatedProjects { get; set; } = new();
    public List<string> ProcessedSourceFiles { get; set; } = new();
    public List<FileFailureDetail> FailedFiles { get; set; } = new();
    public List<string> LiveLogs { get; set; } = new();
}

public class FileFailureDetail
{
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string FailureReason { get; set; } = string.Empty;
    public string ActionRequired { get; set; } = string.Empty;
}

#region Google Generative Language API Models

// Google Generative Language API Request/Response structures
// Based on: https://ai.google.dev/api/rest/v1beta/models/generateContent

public class GoogleGenerativeLanguageRequest
{
    public List<GoogleContent> contents { get; set; } = new();
    public GoogleGenerationConfig? generationConfig { get; set; }
}

public class GoogleContent
{
    public string role { get; set; } = "user";
    public List<GooglePart> parts { get; set; } = new();
}

public class GooglePart
{
    public string text { get; set; } = string.Empty;
}

public class GoogleGenerationConfig
{
    public float temperature { get; set; } = 0.1f;
    public int? maxOutputTokens { get; set; }
}

public class GoogleGenerativeLanguageResponse
{
    public List<GoogleCandidate> candidates { get; set; } = new();
}

public class GoogleCandidate
{
    public GoogleContent? content { get; set; }
    public string finishReason { get; set; } = string.Empty;
}

#endregion

#endregion
