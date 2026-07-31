#!/usr/bin/env pwsh
# Google Gemini API Diagnostic Tool
# This script tests your API configuration and shows available models

param(
	[string]$ApiKey = "",
	[string]$ApiUrl = "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent"
)

Write-Host "╔════════════════════════════════════════════════════════╗" -ForegroundColor Cyan
Write-Host "║   Google Gemini API Diagnostic Tool                   ║" -ForegroundColor Cyan
Write-Host "╚════════════════════════════════════════════════════════╝" -ForegroundColor Cyan
Write-Host ""

# If no API key provided, try to read from appsettings.json
if (-not $ApiKey) {
	Write-Host "📖 Reading API key from appsettings.json..." -ForegroundColor Yellow
	$appSettings = Get-Content "appsettings.json" -ErrorAction SilentlyContinue | ConvertFrom-Json
	$ApiKey = $appSettings.GeminiSettings.ApiKey
	$ApiUrl = $appSettings.GeminiSettings.ApiUrl

	if ($ApiKey -eq "YOUR_GOOGLE_API_KEY_HERE") {
		Write-Host "❌ ERROR: API key not set in appsettings.json!" -ForegroundColor Red
		Write-Host "   Replace 'YOUR_GOOGLE_API_KEY_HERE' with your actual key" -ForegroundColor Yellow
		exit 1
	}
}

Write-Host "🔑 API Key (last 10 chars): ...$(($ApiKey | Substring -3).substring($ApiKey.length - 10))" -ForegroundColor Green
Write-Host "🌐 API URL: $ApiUrl" -ForegroundColor Green
Write-Host ""

# Test 1: Simple Hello World Request
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Cyan
Write-Host "TEST 1: Simple Request (Hello World)" -ForegroundColor Cyan
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Cyan
Write-Host ""

$requestBody = @{
	contents = @(
		@{
			role = "user"
			parts = @(
				@{ text = "Say 'Hello from Gemini API'" }
			)
		}
	)
	generationConfig = @{
		temperature = 0.1
		maxOutputTokens = 100
	}
} | ConvertTo-Json -Depth 10

# Append API key to URL
$urlWithKey = if ($ApiUrl.Contains("?")) { "$ApiUrl&key=$ApiKey" } else { "$ApiUrl`?key=$ApiKey" }

Write-Host "📤 Sending request..." -ForegroundColor Yellow

try {
	$response = Invoke-WebRequest -Uri $urlWithKey `
		-Method POST `
		-ContentType "application/json" `
		-Body $requestBody `
		-ErrorAction Stop

	Write-Host "✅ Response Status: $($response.StatusCode)" -ForegroundColor Green
	Write-Host ""

	$responseJson = $response.Content | ConvertFrom-Json
	Write-Host "📥 Response Content:" -ForegroundColor Green
	Write-Host ($responseJson | ConvertTo-Json -Depth 10) -ForegroundColor Green

	if ($responseJson.candidates -and $responseJson.candidates[0].content.parts[0].text) {
		Write-Host ""
		Write-Host "✨ AI Response:" -ForegroundColor Green
		Write-Host "`"$($responseJson.candidates[0].content.parts[0].text)`"" -ForegroundColor Cyan
	}
}
catch {
	Write-Host "❌ Request Failed" -ForegroundColor Red
	Write-Host ""
	Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red

	if ($_.Exception.Response) {
		$statusCode = $_.Exception.Response.StatusCode.Value__
		$errorContent = $_.Exception.Response.Content.ReadAsString()

		Write-Host "Status Code: $statusCode" -ForegroundColor Yellow
		Write-Host "Response Content:" -ForegroundColor Yellow
		Write-Host $errorContent -ForegroundColor Yellow
	}
}

Write-Host ""
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Cyan
Write-Host "DIAGNOSTICS COMPLETE" -ForegroundColor Cyan
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Cyan
Write-Host ""

Write-Host "💡 Next Steps:" -ForegroundColor Yellow
Write-Host "  1. If Test 1 succeeded → All configuration is correct! 🎉" -ForegroundColor White
Write-Host "  2. If Test 1 failed with 404 → Model/endpoint issue" -ForegroundColor White
Write-Host "  3. If Test 1 failed with 400 → API key or request format issue" -ForegroundColor White
Write-Host "  4. If empty response → Check appsettings.json configuration" -ForegroundColor White
Write-Host ""
Write-Host "📚 Resources:" -ForegroundColor Yellow
Write-Host "  • Available Models: https://ai.google.dev/models" -ForegroundColor Cyan
Write-Host "  • Google AI Studio: https://aistudio.google.com/app/apikey" -ForegroundColor Cyan
Write-Host "  • Gemini API Docs: https://ai.google.dev/docs" -ForegroundColor Cyan
