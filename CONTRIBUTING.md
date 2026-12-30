# Contributing

Found a bug, or want something? Just open a pull request. An issue is fine too.

This is a personal project made for fun, so I may be slow, and I may say no to things that make it big.

## Before you open a pull request

1. [docs/development.md](docs/development.md) says how to build it and where things are.
2. Format and test: `dotnet tool restore`, `dotnet csharpier format src tests`, `dotnet test tests/PixelPdf.Tests`.
3. Try your change on a **copy** of a PDF.
4. One change for each pull request, and a line on why.

Using AI to write it is fine, all of this was. Say so, and test it yourself.

## What fits

- Native and small: no web app, no browser inside, no server.
- Two themes, Dusk and Lo-fi. Text only, no voice.
- It works with any PDF, not one book.
- A book is never sent anywhere, except the pages of a question that the reader asks a cloud AI.

[CLAUDE.md](CLAUDE.md) has the full rules for the code. They are written for an AI, and work for people too.

## Please do not add

Books or pages of books, in code, tests or issues. The tests write their own small PDFs. Also no keys, names or paths from your PC.
