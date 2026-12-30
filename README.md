# Pixel PDF

<img src="install/dev.dreadwing5.PixelPdf.svg" width="96" alt="Pixel PDF icon">

A small, native PDF reader for Linux. Draw on your PDFs, annotate them, and ask them questions with your own AI.

![Drawing a box around a passage and asking what it is about](docs/ask-about.gif)

## Why I made it

Frustration with Windows, basically. The PDF reader there sucks, and I wanted something lightweight on Linux where I can draw stuff and annotate.

I also have so many PDFs downloaded from the internet, and many are just scans. I wanted something that could scan the PDF, find the right page, and help me organize my notes and understand where they are. So that is what this is.

There are much better PDF readers out there, so try them too. This one is purely made for fun and for my own use. But the era of personalized software is here, and I'm really enjoying it: these were things I had in mind, and now they exist. I'm making it public so that anyone who finds it interesting can use it.

Fuck Windows, let's open source everything.

## What it does

**Ask for the answer.** Draw a box around an exercise and ask "What is the answer for this?". It looks in the answer key at the back of the book and tells you what is printed there, with the page.

![Asking for the answer to an exercise, which comes from the book's answer key](docs/ask-answer.gif)

**Reads scans.** If a page is just an image, it recognises the words on your PC. It even builds the table of contents from the one printed in the book. It knows languages written in Latin letters.

![A scanned book with the table of contents that the app made from its pages](docs/contents.png)

**Bring your own model.** Use Ollama with something like Qwen if you have a good graphics card, or connect Claude Code, Codex or Antigravity. **[How to set up your AI](docs/ai.md)**

<img src="docs/settings.png" width="420" alt="The settings, with Claude Code and Sonnet 5.6 chosen">

And the rest:

- **Annotate:** draw, highlight, underline, strike out, type, erase, comment. It is saved into the PDF itself, so other apps show it too.
- **Find or ask:** Ctrl+F opens one small panel for both.
- **Check your answers:** ask "What did I get wrong in exercise 3.3?". It reads typed answers and ticks, not handwriting.
- **Reading tracker:** a page counts when you really read it, not when you jump past.
- **Two themes:** Dusk is light, Lo-fi is dark.
- Forms, links, thumbnails, two pages, rotate, print. F1 lists all shortcuts.

And there is a cat. It sits above your books, and works on its laptop while your AI thinks.

![The shelf in the Dusk theme, with the cat](docs/shelf.png)

## Install

On Ubuntu 24.04 or later, download the `.deb` from the [releases](https://github.com/dreadwing5/pixel-pdf/releases) and install it from its folder:

```
sudo apt install ./pixel-pdf_1.0.0_amd64.deb
```

To build it yourself, see [docs/development.md](docs/development.md).

## Made with AI

The whole thing was made with Claude Opus 5.6. I'm not taking any credit for it, this was just my idea. I asked for C# because that's my main language, so I hope you don't mind.

It is tested, but I haven't read all the code yet. I will once I get some time, and until then you might know more about it than I do. If anything is wrong with it, I take full responsibility.

## Contributing

Got a request? Just open a PR. You don't have to be good at C#. These help the most:

- **Try it with your PDFs** and [tell me what breaks](https://github.com/dreadwing5/pixel-pdf/issues).
- **Try it on another Linux**, or with another AI. I only use Ubuntu, and only a few models were tried.
- **Read the code** and say what is wrong with it.
- **Build what is missing:** reading handwriting, scans in other alphabets, ARM.

To start, with the .NET 10 SDK installed:

```
git clone https://github.com/dreadwing5/pixel-pdf
cd pixel-pdf
dotnet test tests/PixelPdf.Tests
dotnet run --project src/PixelPdf -- copy-of-a-file.pdf
```

[CONTRIBUTING.md](CONTRIBUTING.md) shows how to set it up, where to find things, and what makes a good bug report or pull request.

## Licence

[MIT](LICENSE). The parts made by others keep their own licences, listed below. Their texts are in `install/licences` and in the package.

## Thanks to

[PDFium](https://pdfium.googlesource.com/pdfium/) (Apache 2.0), packaged by [bblanchon](https://github.com/bblanchon/pdfium-binaries). Recognising words: [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) models through [RapidOcrNet](https://github.com/BobLd/RapidOcrNet) (Apache 2.0), [ONNX Runtime](https://onnxruntime.ai) (MIT) and [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT). [GirCore](https://github.com/gircore/gir.core) (MIT) for GTK in C#. Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT). Font licences are in `src/PixelPdf/Assets/fonts/LICENSE.txt`.
