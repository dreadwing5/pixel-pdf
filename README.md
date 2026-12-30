# Pixel PDF

<img src="install/dev.dreadwing5.PixelPdf.svg" width="96" alt="Pixel PDF icon">

A small PDF reader for Linux. Read, annotate and fill in PDFs, see how much of a book you have really read, and ask Qwen about it. It is one native program in C#: no browser, no server, no .NET to install.

![A page with annotations, in Dusk](docs/reader.png)

<img src="docs/shelf.png" width="640" alt="The shelf, in Lo-fi">

## Install

You need the .NET 10 SDK with Native AOT (`dotnet-sdk-aot-10.0` on Ubuntu), GTK 4.14 and libadwaita 1.5.

```
./install.sh            # builds it and installs into your home folder; no password needed
./install.sh --remove   # takes the program away, keeps your books' progress
```

It adds Pixel PDF to the app menu and to "Open with", and `pixel-pdf file.pdf` to the terminal. Your default PDF app stays as it is; to change it, run `xdg-mime default dev.dreadwing5.PixelPdf.desktop application/pdf`.

## Use it

- **Shelf:** drop PDFs on it, or press the plus. A book opens at once, at the page where you left it.
- **Find or ask:** Ctrl+F. Type words to find them, or a question to ask it. The panel is see-through and closes with Escape.
- **Annotate:** draw, highlight, underline, strike out, type, erase, comment. Everything is saved into the PDF itself five seconds after you stop, so other PDF apps show it too. "Hide annotations" gives you the clean page.
- **Ask about a part:** drag a box with the area tool, or select words, and press the speech bubble.
- **Check your answers:** in a workbook with an answer key, ask "What did I get wrong in unit 1 exercise 3.3?".
- **Reading tracker:** a page counts once nearly all of it was on screen, for long enough to read it. Jumping past does not count. Click the percentage to see time and correct it.
- **Forms, links, contents, thumbnails, two pages, rotate, print, save a copy:** in the bars and the menu.

F1 lists all keyboard shortcuts.

## Qwen

Questions go to Qwen on another computer, through [Ollama](https://ollama.com) and SSH. Nothing goes to a cloud service. Without that computer everything else works, and page studies wait until it is back.

When you add a book, its text is indexed in seconds. Then Qwen looks at each page in the background and writes down what its pictures show and which tips it gives, so those can be found and asked about too. Your questions go first. "Index again" in the menu starts over.

Settings are in `~/.config/pixel-pdf/settings.json`:

| Setting | Meaning | At first |
|---|---|---|
| `laptop` | SSH name of the computer that runs Ollama | `rtx` |
| `model` | Ollama model that can see pictures | `qwen3.5:9b` |
| `local_port` | Port on this PC for the connection | `11435` |

Progress, covers and page studies are in `~/.local/share/pixel-pdf`.

## The code

| Folder | What is in it |
|---|---|
| `src/PixelPdf/Pdf` | PDFium: pages, text, annotations, forms, saving. All of it on one thread, `Engine` |
| `src/PixelPdf/Ask` | Finding words and pages, talking to Qwen, checking answers |
| `src/PixelPdf/Books` | The shelf, and an open book with its background work |
| `src/PixelPdf/Data` | Settings, progress and studies on disk |
| `src/PixelPdf/Ui` | The windows, in GTK 4. `Viewer` is the page area, `Pixel` the cat and the scenes |
| `tests/PixelPdf.Tests` | Tests, on small PDFs they write themselves |

## Thanks to

[PDFium](https://pdfium.googlesource.com/pdfium/) (Apache 2.0), packaged by [bblanchon](https://github.com/bblanchon/pdfium-binaries). [GirCore](https://github.com/gircore/gir.core) (MIT) for GTK in C#. Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT). Font licences are in `src/PixelPdf/Assets/fonts/LICENSE.txt`.
