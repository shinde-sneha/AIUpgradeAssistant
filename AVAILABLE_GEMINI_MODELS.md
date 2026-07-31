# Current Google Gemini API Models (2024)

## Models Currently Available

Based on latest Google AI documentation, here are the models you can use:

### ✅ **Most Reliable** (Recommended First)

#### `gemini-1.5-pro` 
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
  "Model": "gemini-1.5-pro"
}
```
- **Status**: Stable
- **Best for**: Complex analysis, detailed transformations
- **Speed**: Slower but higher quality
- **Free tier**: Yes
- **Use case**: ✅ Ideal for code analysis and refactoring

---

#### `gemini-1.5-flash`
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent",
  "Model": "gemini-1.5-flash"
}
```
- **Status**: Stable
- **Best for**: Fast responses, simple tasks
- **Speed**: Very fast
- **Free tier**: Yes (high quota)
- **Use case**: ✅ Good for migrations and transformations

---

### ⚠️ **Experimental** (May or may not work)

#### `gemini-exp-1114` or latest experimental
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-exp-1114:generateContent",
  "Model": "gemini-exp-1114"
}
```
- **Status**: Experimental/Beta
- **Best for**: Testing latest features
- **Speed**: Variable
- **Free tier**: Sometimes
- **Note**: Name may change, check https://ai.google.dev/models

---

### 🟡 **Older** (Still works but not recommended)

#### `gemini-pro`
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-pro:generateContent",
  "Model": "gemini-pro"
}
```
- **Status**: Stable (but older)
- **Best for**: Compatibility testing
- **Free tier**: Yes
- **Note**: Works in both v1 and v1beta3

---

#### `gemini-pro-vision`
```json
{
  "ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-pro-vision:generateContent",
  "Model": "gemini-pro-vision"
}
```
- **Status**: Stable but older
- **Best for**: Image analysis (not just text)
- **Free tier**: Yes
- **Note**: Supports images, but slower

---

## API Versions

| Version | Status | Best Model | Notes |
|---------|--------|-----------|-------|
| `v1` | Stable | `gemini-pro` | Older, limited models |
| `v1beta1` | Beta | `gemini-pro` | Experimental |
| `v1beta3` | **Current Beta** | `gemini-1.5-flash`, `gemini-1.5-pro` | **Recommended** |
| `v1beta4` | Future | TBD | Check latest docs |

---

## Recommended Configuration by Use Case

### For Code Analysis & Transformation (Your Use Case)

**Option 1: Best Balance (Recommended)**
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
	"Model": "gemini-1.5-pro",
	"ApiKey": "YOUR_KEY_HERE"
  }
}
```
- Fast enough for analysis
- High quality transformations
- Good error handling
- Reliable

**Option 2: Fastest (Budget-Conscious)**
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent",
	"Model": "gemini-1.5-flash",
	"ApiKey": "YOUR_KEY_HERE"
  }
}
```
- Very fast responses
- Lower latency
- High free tier quota (60 req/min)
- Good for simple transformations

**Option 3: Most Stable (Legacy)**
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent",
	"Model": "gemini-pro",
	"ApiKey": "YOUR_KEY_HERE"
  }
}
```
- Oldest, most stable
- Works in `v1` endpoint
- May be slower
- Good fallback

---

## How to Check Current Available Models

### Method 1: Visit Official Doc
- Go to: https://ai.google.dev/models
- Scroll to "Available Models"
- Note down the exact model names
- Use those exact names in your config

### Method 2: List via API
```powershell
# Get list of available models
$ApiKey = "YOUR_KEY"
$url = "https://generativelanguage.googleapis.com/v1beta3/models?key=$ApiKey"
$response = Invoke-WebRequest -Uri $url -Method GET

$response.Content | ConvertFrom-Json | ConvertTo-Json -Depth 10
```

### Method 3: Check in Google AI Studio
- Go to: https://aistudio.google.com/
- Try different models
- See which ones work
- Use those model names

---

## Troubleshooting Model Issues

### Error: "Model not found"
**Solution**: 
- Model name is wrong or retired
- Check https://ai.google.dev/models for current names
- Try a different model from list above

### Error: "Model not supported for API version"
**Solution**:
- Model works in different API version
- Try: `v1beta3` for latest models
- Try: `v1` for stable `gemini-pro`

### Error: "Empty JSON Response"
**Solution**:
- Model might exist but endpoint is wrong
- Try different model: `gemini-1.5-pro` or `gemini-pro`
- Try different API version: `v1` vs `v1beta3`
- Run diagnostic script: `pwsh test-gemini-api.ps1`

---

## Quick Try-This Sequence

If you're getting empty response errors, try these IN ORDER:

### Step 1: Try Latest Pro Model
```json
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
"Model": "gemini-1.5-pro"
```
**Test**: `dotnet run` → Try analysis

### Step 2: If Step 1 fails, try Flash Model
```json
"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent",
"Model": "gemini-1.5-flash"
```
**Test**: `dotnet run` → Try analysis

### Step 3: If Step 2 fails, try Stable Pro (v1)
```json
"ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent",
"Model": "gemini-pro"
```
**Test**: `dotnet run` → Try analysis

### Step 4: If Step 3 fails, check latest models
- Visit: https://ai.google.dev/models
- Note exact model name
- Update config with that exact name
- Test again

---

## Reference

**Google AI Documentation**:
- Models Docs: https://ai.google.dev/models
- API Overview: https://ai.google.dev/docs/gemini_api_overview
- REST API: https://ai.google.dev/docs/rest_api
- Troubleshooting: https://ai.google.dev/docs/troubleshooting

**Get Free API Key**:
- Studio: https://aistudio.google.com/app/apikey
- No credit card required
- Instant access to all models

**Test Models Interactively**:
- Google AI Studio: https://aistudio.google.com/
- Try different models before configuring
- See responses immediately

---

## Note About Model Names

Google sometimes changes model names or retires models:
- `gemini-pro` → `gemini-pro-vision` (added vision support)
- `gemini-2.0-flash` → May be `gemini-exp-1114` (experimental)
- Check official docs regularly for latest names

**Always verify at**: https://ai.google.dev/models before assuming a model exists.
