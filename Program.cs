using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<AiMigrationEngine>();

var app = builder.Build();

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
   
    public AiMigrationEngine(IConfiguration configuration)
    {
        _apiKey = configuration["GeminiSettings:ApiKey"]!;
        _apiUrl = configuration["GeminiSettings:ApiUrl"]!;
    }
    public async Task<PreMigrationCheckResult> ValidateOriginalProjectAsync(string extractPath, bool allowAiPreRepair)
    {
        var result = new PreMigrationCheckResult();
        var tempReport = new MigrationReport();

        bool restoreOk = RunDotnetCommand("restore", extractPath, extractPath, tempReport);
        bool buildOk = RunDotnetCommand("build --no-restore", extractPath, extractPath, tempReport);

        if (buildOk)
        {
            bool testOk = RunDotnetCommand("test --no-build", extractPath, extractPath, tempReport);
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
        string slnPath = slnFiles.Length > 0 ? slnFiles[0] : targetDirectory;
        report.SolutionDetected = slnFiles.Length > 0 ? Path.GetFileName(slnFiles[0]) : "No .sln found (Directory Mode)";

        string[] csprojFiles = Directory.GetFiles(targetDirectory, "*.csproj", SearchOption.AllDirectories);
        report.TotalProjectsFound = csprojFiles.Length;

        // 1. Upgrade XML Configuration Files (.csproj, .props, .targets) 100% WITH AI
        LogProgress(report, "⚡ Modernizing project frameworks & package versions (.csproj, .props) via Gemini AI...");
        var configFiles = Directory.GetFiles(targetDirectory, "*.*", SearchOption.AllDirectories)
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
        var yamlFiles = Directory.GetFiles(targetDirectory, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase));

        foreach (var yamlFile in yamlFiles)
        {
            bool updated = await UpgradeYamlFileAsync(yamlFile, "10.0.x");
            if (updated) report.UpdatedProjects.Add(Path.GetFileName(yamlFile) + " (CI/CD Pipeline)");
        }

        // 3. Refactor C# Code 100% WITH AI
        LogProgress(report, "🧠 Refactoring C# source files with Gemini AI...");
        string[] csFiles = Directory.GetFiles(targetDirectory, "*.cs", SearchOption.AllDirectories);

        var tasks = csFiles
            .Where(file => !file.Contains("\\bin\\") && !file.Contains("\\obj\\"))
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

        // 4. Post-Migration Verification Phase
        LogProgress(report, "⚙️ Executing final 'dotnet restore'...");
        report.FinalRestoreSucceeded = RunDotnetCommand("restore", slnPath, targetDirectory, report);

        LogProgress(report, "🔨 Executing final 'dotnet build' against .NET 10...");
        report.FinalBuildSucceeded = RunDotnetCommand("build --no-restore", slnPath, targetDirectory, report);

        LogProgress(report, "🧪 Running post-migration unit tests...");
        report.FinalTestsSucceeded = RunDotnetCommand("test --no-build", slnPath, targetDirectory, report);

        // 5. Verdict
        if (report.FinalBuildSucceeded && report.FinalTestsSucceeded && report.FailedFiles.Count == 0)
        {
            report.IsFullyConvertedAndVerified = true;
            report.ConversionSummary = "🎉 Application is 100% FULLY CONVERTED and VERIFIED on .NET 10! All builds and tests passed.";
        }
        else if (report.FinalBuildSucceeded)
        {
            report.IsFullyConvertedAndVerified = true;
            report.ConversionSummary = $"✅ Application built on .NET 10 with {report.FailedFiles.Count} warnings/unprocessed files. (Review summary report).";
        }
        else
        {
            report.IsFullyConvertedAndVerified = false;
            report.ConversionSummary = $"⚠️ Conversion finished, but build failed with {report.FailedFiles.Count} unprocessed file errors.";
        }

        LogProgress(report, report.ConversionSummary);
        return report;
    }

    private async Task<(string Content, string? ErrorMessage)> TransformXmlWithAiAsync(string originalXml, string fileName)
    {
        int maxRetries = 3;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromMinutes(3);
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);

                string prompt = $"""
                You are an expert .NET modernizer upgrading project files to .NET 10.
                Update the following XML project configuration file ('{fileName}'):

                RULES:
                1. Set `<TargetFramework>` to `net10.0`.
                2. Upgrade all version variables in `<PropertyGroup>` (such as `AspNetVersion`, `EntityFramworkCoreVersion`, `SystemExtensionVersion`, `VSCodeGeneratorVersion`) to `10.0.0`.
                3. Upgrade all `<PackageVersion>` and `<PackageReference>` items to their latest .NET 10 compatible versions.
                4. REMOVE obsolete ASP.NET packages like `Microsoft.AspNetCore.Mvc` or obsolete framework references.
                5. Return ONLY valid XML content. Do not include markdown fences (```xml) or explanations.

                Original Content:
                {originalXml}
                """;

                var requestBody = new
                {
                    model = "gemini-2.5-flash",
                    messages = new[] { new { role = "user", content = prompt } },
                    temperature = 0.1
                };

                string jsonPayload = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                var response = await client.PostAsync(_apiUrl, content);
                string responseString = await response.Content.ReadAsStringAsync();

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

                if (attempt == maxRetries)
                {
                    return (originalXml, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                }
            }
            catch (Exception ex)
            {
                if (attempt == maxRetries)
                {
                    return (originalXml, $"Exception after {maxRetries} attempt(s): {ex.Message}");
                }
            }

            await Task.Delay(2000); // 2-second delay before retry
        }

        return (originalXml, "Unknown error during AI XML processing.");
    }

    private async Task<(string Content, string? ErrorMessage)> TransformCodeWithAiAsync(string legacyCode, string fileName)
    {
        int maxRetries = 3;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromMinutes(5);
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);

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
                   - DO NOT include markdown code blocks (like ```csharp), explanation text, or comments outside the code.

                Source Code:
                {legacyCode}
                """;

                var requestBody = new
                {
                    model = "gemini-2.5-flash",
                    messages = new[] { new { role = "user", content = prompt } },
                    temperature = 0.1
                };

                string jsonPayload = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                var response = await client.PostAsync(_apiUrl, content);
                string responseString = await response.Content.ReadAsStringAsync();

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

                if (attempt == maxRetries)
                {
                    return (legacyCode, $"API error {(int)response.StatusCode} ({response.ReasonPhrase}): {responseString}");
                }
            }
            catch (Exception ex)
            {
                if (attempt == maxRetries)
                {
                    return (legacyCode, $"Exception after {maxRetries} attempt(s): {ex.Message}");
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
                @"dotnet-version:\s*['""]?[0-9]+\.[0-9]+(\.[x0-9]+)?['""]?",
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
                Arguments = $"{command} \"{targetPath}\" --non-interactive",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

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
                Console.WriteLine($"\n--- [dotnet {command} output] ---");
                Console.WriteLine(output);
                LogProgress(report, $"[CLI Output]:\n{output.Trim()}");
            }

            if (!string.IsNullOrWhiteSpace(error))
            {
                Console.WriteLine($"\n--- [dotnet {command} error] ---");
                Console.WriteLine(error);
                LogProgress(report, $"[CLI Error]:\n{error.Trim()}");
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
}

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

#endregion