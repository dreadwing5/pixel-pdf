# Connect your own AI

Reading, annotating, finding words and reading scanned pages need no AI. Asking questions does, and you choose who answers.

Open the settings with **Ctrl+,** and pick one. Then press **Try it**: it says whether the connection works and how long an answer took.

<img src="settings.png" width="420" alt="The settings, with Claude Code and Sonnet 5.6 chosen">

The arrow beside **Model** lists the models to choose from. You can also type any name, or leave it empty for the usual one.

## Claude Code

1. Install [Claude Code](https://claude.com/claude-code), run `claude` once in a terminal and sign in.
2. Choose **Claude Code** in the settings, and a model if you like, such as `claude-sonnet-5-6`.
3. Press **Try it**.

It uses your own Claude plan. No key is needed or stored.

## Codex and Antigravity

The same way, with the `codex` or `agy` command: install it, sign in once in a terminal, choose it, try it. Type the name of a model if you do not want its usual one. Antigravity is the least tested: it is connected, but has not been seen answering yet.

## A model on this PC

For a graphics card with 8 GB of memory or more. With [Ollama](https://ollama.com):

1. `ollama pull qwen3.5:9b`. Take a model that can see pictures, or it will only get the text of a page.
2. Choose **Local model** and enter the address `http://127.0.0.1:11434/v1`.
3. Pick the model from the list and press **Try it**.

LM Studio, llama.cpp and vLLM work the same way with their own address. LM Studio's is `http://127.0.0.1:1234/v1`.

## Ollama on another computer

For a laptop or PC with a better graphics card. This is my own setup, and what Pixel PDF looks for until you choose something else.

1. Install Ollama on that computer and pull a model.
2. Make sure `ssh name` gets you in without a password, with a key and an entry in `~/.ssh/config`.
3. Choose **Ollama on the laptop** and enter that name. Mine is `rtx`.

Pixel PDF opens the connection itself and starts Ollama if it is not running.

## Searching the web

Off at first. Tick **Search the web when the book does not say** in the settings, and an answer that is not in the book, or may have changed since, is looked up. You see the words it searches for, and the answer ends with links to where it came from.

- **Local model, Ollama on another computer:** Pixel PDF searches DuckDuckGo, or Wikipedia if that does not answer, and can open the pages it found. Only a few search words leave your PC, at most 120 letters, never a page of your book. It opens nothing but what a search found. The model must know how to use tools, as qwen3.5 does.
- **Claude Code and Codex:** they search by themselves, with words they choose from your question and the pages that go with it.
- **Antigravity:** not yet.

## Checking your answers

Write your answers beside an exercise and ask "What did I get wrong?" while that page is open. It works with typed answers, ticks, circles and handwriting, if the book has an answer key. Handwriting is read by the AI you chose. It gets a picture of your pen strokes alone, because it guesses less when it does not see the question.

A misread letter counts as a wrong answer, so look at what it says you wrote. Small models misread more: with qwen3.5:9b most letters were right, but not all.

## Indexing

When you open a PDF, its text is indexed on your PC, without any AI. Scanned pages are recognised first, about a second for each page. You can read meanwhile.

After that, a model can study every page in the background: it writes down what the pictures show and which tips the page gives, so that you can find and ask about those too. That takes hours for a thick book, and your questions go first. You can pause it in the menu, and "Index again" starts over.

**Studying is only ever done by a local model or your other computer**, because it means the whole book. If you choose Claude Code, Codex or Antigravity, they get only the questions you ask. Without a local model there is no studying, and questions still work.

## Where your question goes

| Choice | Where |
|---|---|
| Local model, Ollama on another computer | Stays with you, if the address is yours |
| Claude Code | Anthropic |
| Codex | OpenAI |
| Antigravity | Google |

A question is about the whole book, unless you select something first. It goes out with the text of the pages that fit it best, the book's list of contents, a picture of one page and, when you ask about your own work, your annotations. The commands start in an empty folder, Claude Code and Codex without any tool but the web search if you allow it, and Antigravity in its sandbox, so that nothing written in a book can make them do something.
