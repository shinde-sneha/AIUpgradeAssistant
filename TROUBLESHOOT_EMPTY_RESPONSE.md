# Empty JSON Response Troubleshooting Guide

## The Error You're Getting
```
"Failed to parse Google API response: The input does not contain any JSON tokens"
```

## What This Means
Your app is successfully **connecting** to Google's API, but getting back an empty or non-JSON response. This indicates:
- ✅ Network connection works
- ✅ API endpoint is reachable
- ❌ But: Request is being rejected OR something is wrong with configuration

---

## Root Cause Analysis - Check These (In Order)

### 1️⃣ **MOST LIKELY: Model Name or Format Issue**

Check your `appsettings.json`:
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent",
	"Model": "gemini-1.5-flash"
  }
}
```

**Common problems:**
- Model name might have changed
- Model might not be available in your region
- Model might be in alpha/beta and require different endpoint

**What to try:**
```json
// Option 1: Try latest flash model
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash-latest:generateContent",
"Model": "gemini-1.5-flash-latest"

// Option 2: Try pro model (slower but more stable)
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
"Model": "gemini-1.5-pro"

// Option 3: Try older model that's stable
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-pro:generateContent",
"Model": "gemini-pro"

// Option 4: Try experimental (check https://ai.google.dev/models)
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-exp-1114:generateContent",
"Model": "gemini-exp-1114"
```

---

### 2️⃣ **Check: Is API Version Correct for Model?**

Some models are only available in certain API versions:

```
v1      → gemini-pro (older)
v1beta1 → gemini-1.5-flash (might not work)
v1beta3 → gemini-1.5-flash, gemini-1.5-pro (should work)
v1beta4 → Check latest (if available)
```

**If v1beta3 gives empty response, try:**
```json
"ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent"
```

---

### 3️⃣ **Check: API Key Validity**

Even though you said it's correct, verify:

1. Get new key from: https://aistudio.google.com/app/apikey
2. Generate → Copy exact key
3. Update `appsettings.json`:
   ```json
   "ApiKey": "AIza_YOUR_ACTUAL_KEY_HERE"
   ```
4. Make sure NO spaces, NO quotes added

**Test with Curl:**
```powershell
$apiKey = "YOUR_KEY"
$url = "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent?key=$apiKey"
$body = @{
	contents = @(@{ role = "user"; parts = @(@{ text = "Hello" }) })
} | ConvertTo-Json

Invoke-WebRequest -Uri $url -Method POST -ContentType "application/json" -Body $body
```

---

### 4️⃣ **Check: Is Model Available in Your Region?**

Some models are region-restricted:
- Africa, India, some Asian regions might not have access
- Try VPN to US/EU if in restricted region
- OR check Google's availability: https://ai.google.dev/models

---

### 5️⃣ **Check: Request/Response Format Changed in v1beta3**

The response structure might be slightly different between API versions.

**Your parser currently handles:**
```json
{
  "candidates": [
	{
	  "content": {
		"parts": [
		  { "text": "response" }
		]
	  }
	}
  ]
}
```

**But Google might return:**
```json
{
  "candidates": [
	{
	  "content": {
		"parts": [
		  { "text": "response" }
		],
		"role": "model"
	  },
	  "finishReason": "STOP"
	}
  ]
}
```

This should still parse fine. But if structure is **completely different**, that's why you get empty.

---

## How to Verify What's Happening

### Option A: Run the Diagnostic Script
```powershell
pwsh test-gemini-api.ps1
```

This will:
- ✅ Test your API key
- ✅ Show actual Google response
- ✅ Tell you if model exists
- ✅ Show error details

### Option B: Test with Simple Python Script
```python
import requests
import json

API_KEY = "YOUR_KEY"
url = f"https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent?key={API_KEY}"

data = {
	"contents": [{
		"role": "user",
		"parts": [{"text": "Say hello"}]
	}]
}

response = requests.post(url, json=data)
print(f"Status: {response.status_code}")
print(f"Response: {response.text}")
```

### Option C: Test with Postman
1. Open Postman
2. Create POST request
3. URL: `https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent?key=YOUR_KEY`
4. Body (JSON):
```json
{
  "contents": [{
	"role": "user",
	"parts": [{"text": "Hello"}]
  }]
}
```
5. Send → See what you get back

---

## Expected Response Format

### ✅ Success Response:
```json
{
  "candidates": [
	{
	  "content": {
		"parts": [
		  {
			"text": "Hello! How can I help you today?"
		  }
		],
		"role": "model"
	  },
	  "finishReason": "STOP"
	}
  ]
}
```

### ❌ Error Responses:
```json
{
  "error": {
	"code": 404,
	"message": "The model `models/gemini-1.5-flash` does not exist",
	"status": "NOT_FOUND"
  }
}
```

```json
{
  "error": {
	"code": 400,
	"message": "Invalid API key",
	"status": "INVALID_ARGUMENT"
  }
}
```

```json
{
  "error": {
	"code": 429,
	"message": "The rate limit for the model has been exceeded",
	"status": "RESOURCE_EXHAUSTED"
  }
}
```

### ❌ Empty Response (Your Current Issue):
```
[Nothing - completely empty]
```

This usually means:
- Model doesn't exist in that API version
- Endpoint URL is wrong
- Different response format than expected

---

## Quick Fix Checklist

- [ ] Visit https://ai.google.dev/models
- [ ] Note the exact model names available
- [ ] Pick the LATEST available model
- [ ] Update `appsettings.json` with exact model name
- [ ] Visit https://aistudio.google.com/app/apikey
- [ ] Generate new API key (or verify existing one)
- [ ] Update API key in `appsettings.json`
- [ ] Run: `dotnet build`
- [ ] Run: `dotnet run`
- [ ] Test with diagnostic script: `pwsh test-gemini-api.ps1`
- [ ] If still fails, share output from diagnostic script

---

## Most Likely Fix

Based on "empty JSON response", try these models IN THIS ORDER:

1. **First try:**
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-exp-1114:generateContent",
  "Model": "gemini-exp-1114"
}
```

2. **If that fails:**
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent",
  "Model": "gemini-pro"
}
```

3. **If that fails:**
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
  "Model": "gemini-1.5-pro"
}
```

---

## Resources

- **Google AI Models**: https://ai.google.dev/models
- **API Reference**: https://ai.google.dev/docs/gemini_api_overview
- **Get API Key**: https://aistudio.google.com/app/apikey
- **Troubleshooting**: https://ai.google.dev/docs/troubleshooting
- **Available Endpoints**: https://generativelanguage.googleapis.com/$discovery/rest?version=v1

---

## Still Stuck?

If none of the above work:

1. **Run diagnostic script**: `pwsh test-gemini-api.ps1`
2. **Copy the output**
3. **Check**: What status code do you get? (200, 404, 400, 429, etc.)
4. **Share**: The exact error message you get

This will tell us exactly what Google's server is sending back, which currently we're not seeing because it's not valid JSON.
