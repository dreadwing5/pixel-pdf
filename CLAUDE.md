# Pixel PDF

A native Linux PDF reader in C# (.NET 10 Native AOT, GTK 4 and libadwaita through GirCore, PDFium). `README.md` is for readers of the app and stays short, `docs/development.md` explains the parts, `docs/ai.md` how to connect an AI, `docs/decisions.md` why things are so.

## Rules from the owner

- Native only: no web app, no browser view, no server. C# for all of it. Keep it small.
- Two themes and no more: Dusk (light) and Lo-fi (dark).
- Text only: no voice, no reading aloud.
- Say "annotations", never "notes".
- Scan or text is decided for each page by the app, never asked.
- Works with any PDF. The IELTS guide is only the test book, and the README does not name it.
- Find and ask share one small see-through panel.
- The look follows the owner's earlier Book Guide (`../ielts-guide`): pixel icons instead of words, little text, the cat. Change neither colours nor art without asking.

## The reader's files are precious

- Never test on a real book. Copy it, and give the app its own `XDG_CONFIG_HOME` and `XDG_DATA_HOME`.
- Never commit a book. `.gitignore` keeps PDFs out.
- `Document.Save` writes a whole new file, opens it to check it, and only then puts it in place. Keep it that way.
- A book's text, name or annotations stay on this PC and the owner's own laptop. The only way out is a question the reader asks after choosing Claude Code, Codex or Antigravity in the settings. Page studies never go there. If the reader allows it, a local model may also search the web: only a few search words go out, and only pages that a search found are opened. Do not test those with a real book: `tests` and your own sample are for that.

## Working agreements

- The repo is `dreadwing5/pixel-pdf` on GitHub, meant to be public: nothing personal in code, commits, pictures or issues. Do not push to `main` or change who can see it without the owner's approval.
- Commit atomically and only when asked. Name branches `<type>/<short-description>`: `feature/`, `fix/`, `refactor/`, `chore/` or `release/`. Never merge into `main` without approval.
- Record trade-offs in `docs/decisions.md`, newest first: the decision, why, the trade-off, when to revisit.
- Prefer removing something over adding something.

## Code guidelines

- Inline comments are `// TODO:`, `// NOTE:` or `// HACK:` and nothing else, on their own line, and say why, not what. `///` summaries are fine.
- Delete what is unused in the same change. No stubs, no settings nothing reads.
- Tunable numbers are named constants, with the unit in the name or the summary.
- Only `Engine` may call PDFium. The UI reads the lists it publishes, which are replaced, never changed.
- `Adw.Module.Initialize()` runs before any static GTK object is made.
- A model's words are never trusted blindly: page numbers must exist, and a "book's answer" must be printed in the key, and the reader's answer must be in their annotations.

## Make a release

Raise `Version` in `Directory.Build.props`, run `./package.sh`, try the package, and only with the owner's approval tag `v<version>` and add the `.deb` to a GitHub release.

## Check a change

1. `dotnet csharpier format src tests` (once: `dotnet tool restore`).
2. `dotnet test tests/PixelPdf.Tests`.
3. Run it on a copy of a book, in both themes, and look at it.
4. `./install.sh` builds the native program. A trimming warning there is an error.
