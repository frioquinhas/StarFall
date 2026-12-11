# Automatic look judge: sends a concept reference and an in-game capture to the free Gemini vision API and asks
# for a similarity score and a concrete list of differences. Usage: .\judge.ps1 <reference> <capture> [model]
param([string]$ref, [string]$game, [string]$model = '')
$k = (Get-Content 'C:\Users\Frias\Desktop\StarFall\ExternalAssets\gemini_key.txt' -Raw).Trim()
function Part($p) {
    $mime = if ($p -match '\.png$') { 'image/png' } else { 'image/jpeg' }
    @{ inline_data = @{ mime_type = $mime; data = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path $p))) } }
}
$prompt = @'
Image 1 is the target concept art for a video game. Image 2 is a real-time capture from the game engine trying to match its look (ignore HUD/UI overlays in image 1, and ignore that exact objects differ in design).
Judge only the visual look: lighting direction and warmth, colour palette, contrast/exposure, sky, atmosphere and haze, materials, level of detail, scale and composition, density of scene dressing.
Answer in this exact format:
SCORE: <0-100 similarity of overall look>
TOP FIXES:
1. <most impactful concrete change to make image 2 look like image 1, in rendering terms (e.g. "raise warm key light on ships", "add volumetric cloud sea below horizon")>
2. ...
(up to 6, most impactful first, one line each)
'@
$body = @{ contents = @(@{ parts = @(@{ text = $prompt }, (Part $ref), (Part $game)) }); generationConfig = @{ temperature = 0.2 } } | ConvertTo-Json -Depth 10 -Compress
# tries the models in turn (the free tier is often busy): the first that answers is the reviewer for this pair
$models = if ($model) { @($model) } else { @('gemini-3.5-flash', 'gemini-flash-latest', 'gemini-3-flash-preview', 'gemini-2.5-flash', 'gemini-2.5-flash-lite', 'gemini-flash-lite-latest') }
foreach ($m0 in $models) {
    for ($try = 0; $try -lt 2; $try++) {
        try {
            $r = Invoke-RestMethod -Method Post -Uri "https://generativelanguage.googleapis.com/v1beta/models/${m0}:generateContent" -Headers @{ 'x-goog-api-key' = $k } -ContentType 'application/json' -Body $body -TimeoutSec 180
            Write-Output "[reviewer: $m0]"
            $r.candidates[0].content.parts | ForEach-Object { $_.text }
            return
        } catch { $e = "$($_.Exception.Message) $($_.ErrorDetails.Message)"; Write-Output "[$m0] $($e.Substring(0, [Math]::Min(160, $e.Length)))"; if ($e -match 'NOT_FOUND|INVALID|429') { break }; Start-Sleep 8 }
    }
}
