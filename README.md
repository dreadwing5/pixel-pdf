# Pixel PDF

<img src="install/dev.dreadwing5.PixelPdf.svg" width="96" alt="Pixel PDF icon">

A small, native PDF reader for Linux. Draw on your PDFs, annotate them, and ask them questions with your own AI model.

![A page with annotations, in Dusk](docs/reader.png)

<img src="docs/shelf.png" width="640" alt="The shelf, in Lo-fi">

## Why I made it

Frustration with Windows, basically. The PDF reader there sucks, and I wanted something lightweight on Linux where I can draw stuff and annotate.

I also have so many PDFs downloaded from the internet. I was preparing for my IELTS with a scanned guide, and I wanted something that could scan the PDF, find the right page, and help me organize my notes and understand where they are. So that is what this is.

**Bring your own model.** Use Ollama with something like Qwen if you have a good graphics card, or connect Claude Code, Codex or Antigravity (`agy`). Pixel PDF indexes your PDF and you ask it questions. Even if a page is just an image, it reads the words on it.

**The whole thing is made with Claude.** I'm not taking any credit for it, this was just my idea. I asked for C# because that's my main language, so I hope you don't mind. I'll read the code once I get some time and understand how it all works. Until then, you might know more about it than I do.

There are much better PDF readers out there, so try them too. This one is purely made for fun and for my own use. But the era of personalized software is here, and I'm really enjoying it: these were things I had in mind, and now they exist. I'm making it public so that anyone who finds it interesting can use it.

Got a request? Just open a PR.

Fuck Windows, let's open source everything.

## Install

On Ubuntu 24.04 or later, download the `.deb` from the [releases](https://github.com/dreadwing5/pixel-pdf/releases) and install it from its folder:

```
sudo apt install ./pixel-pdf_1.0.0_amd64.deb   # remove it with: sudo apt remove pixel-pdf
```

Or build it yourself. You need the .NET 10 SDK with Native AOT (`dotnet-sdk-aot-10.0` on Ubuntu), GTK 4.14 and libadwaita 1.5.

```
./install.sh            # builds it and installs into your home folder; no password needed
./install.sh --remove   # takes the program away, keeps your books' progress
./package.sh            # builds the package into dist/
```

Use one or the other: a version in the home folder is started before the package. Progress and settings are the same for both.

It adds Pixel PDF to the app menu and to "Open with", and `pixel-pdf file.pdf` to the terminal. Your default PDF app stays as it is; to change it, run `xdg-mime default dev.dreadwing5.PixelPdf.desktop application/pdf`.

## Use it

- **Shelf:** drop PDFs on it, or press the plus. A book opens at once, at the page where you left it.
- **Find or ask:** Ctrl+F. Type words to find them, or a question to ask it. The panel is see-through and closes with Escape.
- **Annotate:** draw, highlight, underline, strike out, type, erase, comment. Everything is saved into the PDF itself five seconds after you stop, so other PDF apps show it too. "Hide annotations" gives you the clean page.
- **Ask about a part:** drag a box with the area tool, or select words, and press the speech bubble.
- **Check your answers:** in a workbook with an answer key, ask "What did I get wrong in unit 1 exercise 3.3?".
- **Reading tracker:** a page counts once nearly all of it was on screen, for long enough to read it. Jumping past does not count. Click the percentage to see time and correct it.
- **Scanned books:** Pixel PDF looks at each page and decides by itself. A page with text is used as it is; on a page that is only a picture, the words are recognised on this PC. That takes about a second for each page, once, while you read. Then finding, selecting, contents and questions work as in any other book. It knows languages written in Latin letters.
- **Contents:** from the PDF, or else from the contents list printed on its first pages.
- **Forms, links, thumbnails, two pages, rotate, print, save a copy:** in the bars and the menu.

F1 lists all keyboard shortcuts.

## Who answers

Reading, annotating, finding words and scanned pages need no AI at all. For questions, choose first who answers, in the settings (Ctrl+,), and press "Try it" to see whether it works. Out of the box it looks for my own setup, a laptop that SSH knows as `rtx`, so you will want to change that.

| Choice | What it is | Where your question goes |
|---|---|---|
| Ollama on the laptop | [Ollama](https://ollama.com) on another computer of yours, through SSH | Stays with you |
| Local model | Any model behind an OpenAI-style address: LM Studio, llama.cpp, vLLM, or Ollama at `http://127.0.0.1:11434/v1` | Stays with you, if the address is yours |
| Claude Code, Codex, Antigravity | The `claude`, `codex` or `agy` command, if you have it and are signed in | To Anthropic, OpenAI or Google, on your own plan |

Antigravity is the least tested: it is connected, but nobody has seen it answer yet.

A question goes out with the text of the pages it is about, a picture of one of them and, when you ask about your own work, your annotations on them. The commands start in an empty folder, Claude Code and Codex without their tools and Antigravity in its sandbox, so that nothing written in a book can make them do something.

When you add a book, its text is indexed first. Then a model looks at each page in the background and writes down what its pictures show and which tips it gives, so those can be found and asked about too. That is only ever done by the laptop or a local model, never by a company's, because it is the whole book. Your questions go first. "Index again" in the menu starts over.

Settings are in `~/.config/pixel-pdf/settings.json`. One is only there: `local_port`, the port on this PC for the connection to the laptop, at first `11435`.

Progress, covers, recognised words and page studies are in `~/.local/share/pixel-pdf`.

## The code

| Folder | What is in it |
|---|---|
| `src/PixelPdf/Pdf` | PDFium: pages, text, annotations, forms, saving. All of it on one thread, `Engine` |
| `src/PixelPdf/Scans` | Recognising the words on scanned pages |
| `src/PixelPdf/Ask` | Finding words and pages, the contents, checking answers. `Helpers` are the AIs that can answer |
| `src/PixelPdf/Books` | The shelf, and an open book with its background work |
| `src/PixelPdf/Data` | Settings, progress and studies on disk |
| `src/PixelPdf/Ui` | The windows, in GTK 4. `Viewer` is the page area, `Pixel` the cat and the scenes |
| `tests/PixelPdf.Tests` | Tests, on small PDFs they write themselves |

## Licence

[MIT](LICENSE). The parts made by others keep their own licences, listed below. Their texts are in `install/licences` and in the package.

## Thanks to

[PDFium](https://pdfium.googlesource.com/pdfium/) (Apache 2.0), packaged by [bblanchon](https://github.com/bblanchon/pdfium-binaries). Recognising words: [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) models through [RapidOcrNet](https://github.com/BobLd/RapidOcrNet) (Apache 2.0), [ONNX Runtime](https://onnxruntime.ai) (MIT) and [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT). [GirCore](https://github.com/gircore/gir.core) (MIT) for GTK in C#. Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT). Font licences are in `src/PixelPdf/Assets/fonts/LICENSE.txt`.
