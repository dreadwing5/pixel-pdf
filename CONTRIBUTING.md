# Contributing

Bugs, ideas, small fixes, a feature you miss: all welcome. Just open a pull request. If you are not sure it fits, open an issue first and ask, so you don't work for nothing.

This is a personal project made for fun, so I may be slow to answer, and I may say no to things that make it big. You don't need to know C# or GTK well. The code was written by an AI, and a second pair of eyes is worth a lot.

## Good ways to help

- **Try it with your PDFs** and tell me what breaks: forms, odd scans, huge books, right-to-left text.
- **Try it on another Linux.** It is only tested on Ubuntu 24.04.
- **Read the code** and say what is wrong or too complicated.
- **Try another AI.** Antigravity has not been seen answering yet, and only a few local models were tried.
- **Things it cannot do yet:** search handwriting, recognise scans in alphabets other than Latin, run on ARM.

## Report a bug

Please say:

1. What you did, what you expected, and what happened instead.
2. Your Linux and its version, and the version of Pixel PDF.
3. What it prints when you start it in a terminal with `pixel-pdf file.pdf`.
4. For a problem with answers: which AI and model you use, and your question.

A small PDF that shows the problem helps the most, if it is yours to share. Please do not attach books, or anything private.

## Set it up

You need the .NET 10 SDK, GTK 4.14 and libadwaita 1.5. On Ubuntu 24.04 or later:

```
sudo apt install dotnet-sdk-10.0 dotnet-sdk-aot-10.0 libgtk-4-1 libadwaita-1-0
git clone https://github.com/dreadwing5/pixel-pdf
cd pixel-pdf
dotnet tool restore
dotnet test tests/PixelPdf.Tests
```

Run it with settings and progress of its own, so that it does not touch the ones you use:

```
export XDG_CONFIG_HOME=/tmp/pixel-pdf/config XDG_DATA_HOME=/tmp/pixel-pdf/data
dotnet run --project src/PixelPdf -- copy-of-a-file.pdf
```

**Always use a copy of a PDF.** Annotations are saved into the file itself.

No AI is needed for most of the code. To work on questions and answers, [connect one](docs/ai.md).

## Find your way

| You want to change | Look in |
|---|---|
| How pages are drawn, read or saved | `src/PixelPdf/Pdf` |
| Recognising scanned pages | `src/PixelPdf/Scans` |
| Finding, questions, the contents, the answer key | `src/PixelPdf/Ask` |
| An AI that can answer | `src/PixelPdf/Ask/Helpers`, one small class for each |
| What an AI may look up, such as the web | `src/PixelPdf/Ask/Tools` |
| Windows, buttons, the settings | `src/PixelPdf/Ui` |
| The cat and the scenes | `src/PixelPdf/Ui/Pixel` |

[docs/development.md](docs/development.md) has the rest, and [docs/decisions.md](docs/decisions.md) says why things are as they are. Look there before you change something that seems odd.

## Make a change

1. Make a branch: `fix/thumbnail-size` or `feature/arabic-scans`.
2. Change one thing. Two things are two pull requests.
3. Add a test if it can be tested without a window. The tests write their own small PDFs, see `SmallPdf.cs`.
4. Format and test:
   ```
   dotnet csharpier format src tests
   dotnet test tests/PixelPdf.Tests
   ```
5. If you touched a window, look at it in both themes, Dusk and Lo-fi.
6. If you chose between two ways, add a few lines to `docs/decisions.md`: what, why, and what it costs.

The rules for the code are in [CLAUDE.md](CLAUDE.md). They are written for an AI and work for people too. The main ones: only `Engine` calls PDFium, comments say why and not what, and unused code goes.

## Open the pull request

A good one has:

- a title that says what changes, such as "Keep the zoom when turning a page";
- a line or two on why;
- a picture or a short recording, if it can be seen;
- what you tested, and what you did not.

It does not have to be perfect. Open it early if you want to talk about it.

**Using AI is fine**, all of this was made with it. Say so, and try the result yourself before you send it.

## What fits, and what doesn't

| Fits | Doesn't |
|---|---|
| Native and small | A web app, a browser inside, a server |
| Works with any PDF | Made for one book |
| Two themes, Dusk and Lo-fi | More themes |
| Text | Voice, reading aloud |
| The reader decides what an AI gets | Sending a book anywhere unasked, or collecting data |

## Please keep out

Books and pages of books, keys and passwords, and names or paths from your PC. That goes for code, tests, pictures and issues.

By sending a change you agree that it is published under the [MIT licence](LICENSE).
