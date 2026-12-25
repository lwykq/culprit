<p align="center">
  <img src="pictures/icon.png" width="110" alt="Culprit, a suspect in orange in front of a line-up wall">
</p>

<h1 align="center">Culprit</h1>

<p align="center">Your PC lags, you press a key, and it tells you who did it.<br>by lwykq</p>

<p align="center">
  <a href="https://github.com/lwykq/culprit/releases/latest/download/Culprit-Setup.exe"><b>Download for Windows</b></a>
</p>

<p align="center"><a href="https://t.me/lwykqs">Telegram</a> · <a href="https://www.youtube.com/@lwykq">YouTube</a></p>

<p align="center"><img src="pictures/verdict.gif" width="460" alt="Four apps in a police line-up. The light stops at Windows' virus scanner, which used 71% of the processor."></p>

Lag is usually over before the Task Manager is even open. Culprit remembers the last five minutes, so you can ask afterwards.

1. Your PC lags.
2. You press **Ctrl+Shift+F9**.
3. It says who it was, how much it took, and what you can do about it. Press the keys again and it's gone.

It's free, there's no account, and it's one small program. If you like it, give it a star at the top of this page. That helps other people find it.

## What it can tell you

| It says | That means |
|---|---|
| **It was Chrome.** | An app took so much of your processor, graphics card, disk or memory that everything else had to wait. |
| **It was your game itself.** | Nothing else was in its way. Lower graphics settings help. |
| **They did it together.** | Lots of small apps filled your PC. |
| **It was your connection.** | Your router was slow or didn't answer. |
| **Nobody did it.** | Your PC was fine. If it was an online game, it was probably the internet or their server. |

In the line-up, everybody is as tall as the share they took.

It knows what's behind the strange names. `MsMpEng.exe` is Windows' virus scanner, `TiWorker.exe` is Windows Update, and it knows which part of Windows is behind each `svchost.exe`.

If it was a normal app, there's a button that asks it to close. That's like clicking its X, so it can still ask you to save first.

<img src="pictures/window.png" width="430" alt="The list of who did it the most, and the settings">

## Install

You need Windows 10 or 11.

1. [Download Culprit-Setup.exe](https://github.com/lwykq/culprit/releases/latest/download/Culprit-Setup.exe) and open it. You'll probably see [a blue warning](#the-blue-warning). Click **More info** and then **Run anyway**.
2. Click through the setup.
3. Culprit opens. After that it's the icon with the orange suspect next to the clock.

If you don't want to install anything, [download Culprit.exe](https://github.com/lwykq/culprit/releases/latest/download/Culprit.exe) and double-click it.

It can only see lag while it's running, so turn on **Start with Windows** in its window. You can change the shortcut there too.

### The blue warning

![Windows protected your PC](pictures/warning.jpg)

It doesn't mean Windows found a virus. It means Windows doesn't know who made this, and small projects get that a lot. Only click **Run anyway** if you got the file from this page.

If Windows says it found a **virus** or a **threat**, that's something else. Don't start it, delete the file and [tell me](https://github.com/lwykq/culprit/issues).

If it says **Smart App Control** blocked it, it can't run on your PC yet. Don't turn that off just for this.

## Is it safe?

- It only looks. The one thing it can do to another app is ask it to close, and only when you click that button.
- It needs no admin rights.
- It sends nothing to the internet. Every two seconds it asks your own router "are you there?", and that stays at home.
- The last five minutes are only in memory. The only things it saves are your settings, the list of who did it and a small log when something goes wrong, in `%APPDATA%\Culprit`.
- All the code is on this page, and GitHub builds the downloads from it.

With the [GitHub CLI](https://cli.github.com) you can check that GitHub made your file from this code:

```
gh attestation verify Culprit-Setup.exe --repo lwykq/culprit
```

That proves where the file comes from. It doesn't prove that the code has no mistakes.

## Doesn't it make my PC slower?

On my PC it needs less than 1% of one processor core. If it ever takes too much, it stands in the line-up like everybody else.

## Good to know

- It names whoever took the most while your PC was struggling. That's nearly always the reason, but it isn't proof. When it isn't sure, it says "probably".
- It can't see your internet behind the router, how hot your PC is, or very short stutters of less than a second or two.
- Some games fill the whole screen in a way that nothing can be shown on top. Turn on **Say it out loud** for those, or press the shortcut and look after you leave the game.
- `Culprit.exe --ask` does the same as the shortcut. That's handy for a Stream Deck or a mouse button.

## What isn't tested yet

I tried it on Windows 11, and there are automatic tests for the rest, with a program that eats the whole processor on purpose. These things could still have mistakes:

- Windows 10
- laptops and Wi-Fi that really drops out
- slow hard disks and PCs that really run out of memory
- games in real full screen

If it blames the wrong one, open an [issue](https://github.com/lwykq/culprit/issues) and write what it said and what it really was.

## Removing it

Remove it in the Windows settings under **Apps**. If you only have the one file, turn off **Start with Windows**, quit it and delete the file.

## Build it yourself

You don't have to install anything for that, the compiler is already in Windows. Download the code and double-click `build.cmd`. Then it's in the `out` folder. `build.cmd test` also runs the tests.

## More from me

- [Maximus](https://github.com/lwykq/maximus), a penguin that sits on your screen and does stuff on your PC
- [Whenever](https://github.com/lwykq/whenever), type one sentence and your PC does it from then on

## Rights

Free to download and use, also at school or work, and you can change your own copy. Please don't upload it somewhere else or sell it. The details are in [LICENSE](LICENSE).
