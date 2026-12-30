# How it is built

C# on .NET 10, compiled to machine code with Native AOT. GTK 4 and libadwaita for the windows, PDFium for the PDFs. [decisions.md](decisions.md) says why, and what each choice costs.

## Build it

You need the .NET 10 SDK with Native AOT (`dotnet-sdk-aot-10.0` on Ubuntu), GTK 4.14 and libadwaita 1.5.

```
./install.sh                       # builds it and installs into your home folder; no password needed
./install.sh --remove              # takes the program away, keeps your books' progress
./package.sh                       # builds the .deb into dist/
dotnet test tests/PixelPdf.Tests   # runs the tests
```

Use the home folder or the package, not both: a version in the home folder is started before the package. Progress and settings are the same for both.

## The code

| Folder | What is in it |
|---|---|
| `src/PixelPdf/Pdf` | PDFium: pages, text, annotations, forms, saving. All of it on one thread, `Engine` |
| `src/PixelPdf/Scans` | Recognising the words on scanned pages |
| `src/PixelPdf/Ask` | Finding words and pages, the contents, checking answers. `Helpers` are the AIs that can answer, `Tools` what they may look up |
| `src/PixelPdf/Books` | The shelf, and an open book with its background work |
| `src/PixelPdf/Data` | Settings, progress and studies on disk |
| `src/PixelPdf/Ui` | The windows, in GTK 4. `Viewer` is the page area, `Pixel` the cat and the scenes |
| `tests/PixelPdf.Tests` | Tests, on small PDFs they write themselves |

## Files on your PC

| Where | What |
|---|---|
| `~/.config/pixel-pdf/settings.json` | Settings. One is only there: `local_port`, the port on this PC for the connection to another computer, at first `11435` |
| `~/.local/share/pixel-pdf` | Progress, covers, recognised words and page studies |

Annotations are not there: they are saved into the PDF itself.
