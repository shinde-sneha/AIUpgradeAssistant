# Google Gemini API Setup Guide

## Why We Changed Models

The previous model `gemini-2.5-flash` is no longer available. We've updated to use **`gemini-1.5-flash`** which is:
- ✅ **Free tier available** (60 requests/minute)
- ✅ **Actively maintained** by Google
- ✅ **Fast and cost-effective**
- ✅ **Perfectly suitable** for code analysis and transformation

---

## Step-by-Step Setup

### 1. Get Your Free Google API Key

1. Visit: **https://aistudio.google.com/app/apikey**
2. Sign in with your Google account (create one if needed)
3. Click **"Create API Key"** button
4. Copy your API key (it starts with `AIza...`)

### 2. Update Your Configuration

Edit `appsettings.json` in your project:

```json
{
  "GeminiSettings": {
	"ApiKey": "YOUR_ACTUAL_API_KEY_HERE",
	"ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-1.5-flash:generateContent",
	"Model": "gemini-1.5-flash",
	"ApiProvider": "GoogleGenerativeLanguage"
  }
}
```

**Replace `YOUR_ACTUAL_API_KEY_HERE`** with your key from step 1.

### 3. Test Your Setup

1. Start the application: `dotnet run`
2. Upload a repository to analyze
3. Check the logs for:
   - ✅ `"API settings appear configured. Model: gemini-1.5-flash"`
   - ✅ Successful XML transformations
   - ✅ Successful C# code refactoring

---

## What's New in Error Handling

The application now provides **much better error messages**:

### If model is unavailable:
```
Google API Error: This model models/gemini-1.5-flash is no longer available to new users...
```
→ **Action**: Update to a newer model (see alternative models below)

### If API key is invalid:
```
Google API Error: API key not valid. Please pass a valid API key.
```
→ **Action**: Check your API key in appsettings.json

### If rate limited (429):
```
[Automatic retry after exponential backoff]
```
→ **Action**: None needed, automatic retry

---

## Alternative Models (if gemini-1.5-flash is unavailable)

If you get "This model is no longer available", try these in order:

1. **`gemini-1.5-pro`** - Better quality, slightly slower
   ```json
   "ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-1.5-pro:generateContent",
   "Model": "gemini-1.5-pro"
   ```

2. **`gemini-pro`** - Older but still available
   ```json
   "ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent",
   "Model": "gemini-pro"
   ```

---

## Free Tier Limits

- ✅ **60 requests per minute** (plenty for analysis)
- ✅ **No credit card required**
- ✅ **Generous token limits** per request

---

## Troubleshooting

### Error: "API key not valid"
- ✅ Check you copied the full key correctly
- ✅ Make sure there are no leading/trailing spaces
- ✅ Regenerate key if unsure

### Error: "This model ... is no longer available"
- ✅ Try different model from "Alternative Models" section above
- ✅ Visit https://ai.google.dev/models to see current available models

### Error: "Unknown error during AI code processing"
- This is usually a network timeout or model response issue
- ✅ Check internet connection
- ✅ Try again (automatic retry happens 3 times)
- ✅ Check application logs for more details

### No solution file detected
This is **normal behavior**! The engine scans the directory for:
- ✅ `.sln` files (solution files)
- ✅ `.csproj` files (project files)

If no `.sln` is found, it works in "Directory Mode" analyzing all projects found.

---

## Configuration Validation

When your app starts, it automatically validates:
- ✅ API key is present
- ✅ API URL format is correct
- ✅ Model is configured
- ✅ Provider type is detected

If any validation fails, you'll see a clear error message in startup logs.

---

## Next Steps

1. ✅ Get your API key from https://aistudio.google.com/app/apikey
2. ✅ Update `appsettings.json` with your key
3. ✅ Run `dotnet build` to verify no errors
4. ✅ Start the application: `dotnet run`
5. ✅ Test with a sample repository

---

## Questions?

- Google Generative AI Docs: https://ai.google.dev
- Gemini Model Documentation: https://ai.google.dev/models
- Free API Setup: https://aistudio.google.com/app/apikey
