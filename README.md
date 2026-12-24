# Study Tracker | متتبع الدراسة

A pixel-art study timer for Windows, in Arabic. Every session grows a tree on your land, and skipped days make it wither. It's one 1.4 MB file, works offline, and uses very little RAM.

![The timer](docs/timer.png)

## ⬇️ Download (Windows)

**[Download StudyTracker.exe](../../releases/latest/download/StudyTracker.exe)**: one file, no install.

Windows may show a blue "Windows protected your PC" screen because the app isn't signed. Click **More info → Run anyway**.

<div dir="rtl">

### بالعربي 🇪🇬

1. نزّل **[StudyTracker.exe](../../releases/latest/download/StudyTracker.exe)**
2. دوس عليه دبل كليك، ومش محتاج تسطّب أي حاجة
3. لو ويندوز طلعلك شاشة زرقا مكتوب فيها "Windows protected your PC"، دوس **More info** وبعدين **Run anyway** (ده عشان البرنامج مش متوقّع رقميًا)
4. ابدأ المؤقت وصغّر البرنامج: العدّاد هيفضل شغال، وهيظهرلك إشعار لما الوقت يخلص

</div>

## What it does

- Open stopwatch or 25/5 Pomodoro, with a planned session length
- A land of pixel trees: six long sessions finish a tree
- Daily goal, streak, 14-day chart and time per subject
- Add, edit and delete sessions by hand
- Follows the Windows light or dark theme

![The land](docs/land.png)

## RAM use

| | Processes | RAM in use (private working set) |
|---|---|---|
| Window open | 6 | about 70 to 76 MB |
| Minimized, timer running | 1 | about 2 MB (28 MB committed) |

Measured on Windows 11 with 8 GB of RAM. The page is shown by WebView2, the browser engine that comes with Windows 11, so no browser is bundled. When you minimize the app, that engine is shut down completely and the small native process keeps the time, updates the taskbar title and shows the notifications. The page loads again when you open the window. If you left something half-typed, the page stays loaded so you don't lose it.

## Your data

Everything stays on your PC in `%LOCALAPPDATA%\StudyTracker`. The app makes no account and its page requests nothing from the internet. Deleting that folder deletes your sessions.

## Build it yourself

```bat
powershell -ExecutionPolicy Bypass -File build.ps1
```

This uses the C# compiler that ships with Windows and downloads the WebView2 SDK once from nuget.org. The result is `dist\StudyTracker.exe`.

- `src/index.html`: the whole tracker. It also works on its own in a browser.
- `src/App.cs`: the window, the unloading, and the timer that runs while minimized.

Needs 64-bit Windows 10 or 11. If WebView2 is missing (some Windows 10 PCs), the app opens Microsoft's download page.

Fonts: Cairo and Pixelify Sans, under the SIL Open Font License. See `THIRD-PARTY-NOTICES.txt`.
