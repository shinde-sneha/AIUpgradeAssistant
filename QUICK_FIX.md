# Quick Fix Guide - Empty JSON Response Issue

## Your Current Situation
✅ API Key: Correct  
✅ API Version: `v1beta3` configured  
❌ **Problem**: Getting empty JSON responses from Google API

---

## Root Cause
The model you're using might not be available in the configured endpoint, OR Google's returning an error that we're not parsing correctly.

---

## Immediate Action Items

### Step 1: Try Different Model (Simplest Fix) ⚡

Edit your **`appsettings.json`** and change the Model. Try **ONE** of these:

**Option A: Pro Model (Most Reliable)**
```json
{
  "Logging": {
	"LogLevel": {
	  "Default": "Information",
	  "Microsoft.AspNetCore": "Warning"
	}
  },
  "AllowedHosts": "*",
  "GeminiSettings": {
	"ApiKey": "YOUR_GOOGLE_API_KEY_HERE",
	"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent",
	"Model": "gemini-1.5-pro",
	"ApiProvider": "GoogleGenerativeLanguage"
  }
}
```

**Option B: Flash Model (Fastest)**
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-flash:generateContent",
	"Model": "gemini-1.5-flash"
  }
}
```

**Option C: Stable Legacy (Most Compatible)**
```json
{
  "GeminiSettings": {
	"ApiUrl": "https://generativelanguage.googleapis.com/v1/models/gemini-pro:generateContent",
	"Model": "gemini-pro"
  }
}
```

### Step 2: Rebuild & Test
```powershell
dotnet build
dotnet run
```

### Step 3: Try Analysis
- Upload a test repository
- Check results in migration report
- **If successful** → Done! ✅
- **If still failing** → Go to Step 4

### Step 4: Run Diagnostic (If Still Failing)
```powershell
pwsh test-gemini-api.ps1
```

This will show you:
- ✅ Actual response from Google
- ✅ Whether model exists
- ✅ Exact error message
- ✅ What to fix next

---

## Files Created to Help You

1. **`test-gemini-api.ps1`** - PowerShell diagnostic script
   - Tests your API configuration
   - Shows actual Google response
   - Tells you what's wrong
   - **Run**: `pwsh test-gemini-api.ps1`

2. **`TROUBLESHOOT_EMPTY_RESPONSE.md`** - Deep troubleshooting guide
   - All possible causes
   - Testing methods
   - Expected responses
   - Advanced diagnostics

3. **`AVAILABLE_GEMINI_MODELS.md`** - Model reference
   - All available models
   - API version compatibility
   - Configuration examples
   - Quick try-this sequence

---

## Decision Tree

```
Start with empty response error
	↓
Change to gemini-1.5-pro (Option A)
	├─ Works? → ✅ Done! (Use this model)
	└─ Doesn't work?
		↓
		Try gemini-1.5-flash (Option B)
		├─ Works? → ✅ Done! (Use this model)
		└─ Doesn't work?
			↓
			Try gemini-pro with v1 (Option C)
			├─ Works? → ✅ Done! (Use this model)
			└─ Doesn't work?
				↓
				Run: pwsh test-gemini-api.ps1
				↓
				Check output and see what Google says
				↓
				Follow TROUBLESHOOT_EMPTY_RESPONSE.md
```

---

## What to Do Right Now

1. **Open** `appsettings.json`
2. **Change** to **Option A** (gemini-1.5-pro)
3. **Save** file
4. **Run**: `dotnet build`
5. **Run**: `dotnet run`
6. **Test** with a sample repository
7. **Wait** for results

If it works, you're done! ✅  
If it doesn't work, run the diagnostic script.

---

## Expected Timeline

- **Changing config**: 1 minute
- **Rebuild**: 10-30 seconds
- **Rerun analysis**: 30-60 seconds per repository
- **Get results**: Should see success or specific error

---

## Common Quick Wins

| Issue | Solution |
|-------|----------|
| Empty JSON | Try different model (gemini-1.5-pro) |
| v1 endpoint error | Use v1beta3 instead |
| Model not found | Check https://ai.google.dev/models |
| API key invalid | Get new key from https://aistudio.google.com/app/apikey |
| Rate limited | Wait 1 minute, try again |
| Timeout | Model might be slow, try flash version |

---

## Still Have Questions?

- 📖 **Complete guide**: Read `TROUBLESHOOT_EMPTY_RESPONSE.md`
- 🔧 **Model reference**: Read `AVAILABLE_GEMINI_MODELS.md`
- 🧪 **Test setup**: Run `pwsh test-gemini-api.ps1`
- 🌐 **Official docs**: https://ai.google.dev

---

## TL;DR (Too Long, Didn't Read)

1. Open `appsettings.json`
2. Change model URL to: `https://generativelanguage.googleapis.com/v1beta3/models/gemini-1.5-pro:generateContent`
3. Change model name to: `gemini-1.5-pro`
4. Run: `dotnet build && dotnet run`
5. Test with sample repo
6. If works → Done! If not → Run `pwsh test-gemini-api.ps1` to see error details

Good luck! 🚀
