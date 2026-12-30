# Decisions

What was chosen, why, what it costs, and when to look at it again. Newest first.

## 2026-12-30: The web, when the reader allows it

**Decision.** An AI can search the web if the book does not say. It is off at first. Local models get two tools, a search and reading a page it found; Claude Code and Codex use their own search and no other tool.

**Why.** The owner asked for tools, with web search as one, for when the AI does not know. Off at first, because the app promises that a local model keeps everything at home. A page of a book or of the web can hold instructions, so search words are short and no address is opened that a search did not give: nothing can carry the book away.

**Trade-off.** DuckDuckGo has no interface for programs, so its plain page is read, which can break. Wikipedia is asked then. With a small model the picture of the page makes way for what was found.

**Revisit when** the search breaks often, or Antigravity can be tested.

## 2026-12-30: Handwriting is read when answers are checked

**Decision.** Pen strokes that may be writing are grouped and drawn alone, and the chosen AI reads them. Then they are compared like typed answers, and a second question explains the mistakes. This replaces "For handwriting the app says that it cannot read it".

**Why.** Checking written answers, and learning why one is wrong, is one of the owner's main uses. Shown the whole page, a model guesses the answer instead of reading the letter. The comparison stays a step of its own, so that a bad explanation cannot change it.

**Trade-off.** A misread letter looks like a mistake, so the reply says what was read. A small model gets each group by itself, about a second each; the commands get all of them on one numbered sheet.

**Revisit when** a small model for handwriting runs on this PC. Pixel Note needs one too.

## 2026-12-30: A question is about the whole book

**Decision.** Without a selection, the open page counts only when the question names it ("this page") or asks to check answers written on it. Asking and finding never move the page: answers link to pages, and Find has a button.

**Why.** The owner: "it's going to give me the answer on that page only, not the whole PDF, and I don't want that", and finding "should not actually take me to that place". Before, any "this" or "here" meant the open page.

**Trade-off.** "What does this diagram mean?" needs a box drawn around the diagram first.

**Revisit when** people often ask about the open page without selecting.

## 2026-12-30: Typed text moves, and the tools step aside

**Decision.** Finished text can be dragged, also to another page. While it is typed or dragged, the page is drawn without it and it is painted on top. The strip of colours and sizes hides after four seconds without use, and a setting keeps it open. A closed sidebar still marks its panel.

**Why.** The owner could not move text, saw it doubled while editing and saw cleared text linger. The strip was "staying in the screen forever".

**Trade-off.** Only typed text can be dragged, not drawings. A hidden strip takes one more click to change the colour.

**Revisit when** drawings should move too.

## 2026-12-30: "The answer" comes from the answer key

**Decision.** A question for the answer to an exercise finds the exercise in the book's key and has the model repeat what is printed there. When checking the reader's own answers, only what was typed or marked is judged.

**Why.** Looking things up in the key is the owner's real use. Before, the model solved the exercise by itself, and when checking it made up which letters were written by hand: it reported three mistakes where there was one.

**Trade-off.** In the test book 241 of 310 numbered exercises are found exactly. For most others the key is opened at the right section, because the exercise has no printed answer or the scan was misread. Six find nothing.

**Revisit when** a book with another kind of key turns up.

## 2026-12-30: Open source under MIT

**Decision.** The code is public under the MIT licence, and the package carries the licence texts of everything in it.

**Why.** The owner: "let's open source everything". MIT is short, lets people do what they like, and fits the parts used.

**Trade-off.** Others may sell it or close their version.

**Revisit when** the owner wants changes to stay open; new versions could then use the GPL.

## 2026-12-30: A .deb package for releases

**Decision.** `package.sh` builds a `.deb`, which goes into a GitHub release. `install.sh` stays for installing from the code.

**Why.** The owner wanted a package and a release "rather than just a script", and uses Ubuntu. A `.deb` uses the system's GTK, brings its own menu entry, and is removed like any other program. A Flatpak would bring a second GTK and could not start `ssh`, `claude` or `codex` without leaving its sandbox.

**Trade-off.** Only for Ubuntu 24.04, Debian 13 and later. Installing needs a password, and there are no automatic updates.

**Revisit when** someone wants it on another kind of Linux.

## 2026-12-30: The reader chooses who answers

**Decision.** Five helpers behind one small class, `Helper`: Ollama on the laptop, any local server with an OpenAI-style address, and the commands of Claude Code, Codex and Antigravity. Only the first two study pages in the background.

**Why.** The owner: "we should be able to connect with any local llm", and "our claude code or codex or agy". The commands use the plans they already pay for, so no keys are kept.

**Trade-off.** A command takes 2 to 6 seconds to start and only Claude Code shows its answer while it is written. The options of the commands may change with their versions. Codex is started without the reader's own Codex settings, because those named a model that was gone.

**Revisit when** a command drops one of the options in `Ask/Helpers`, or the owner wants one of them to study pages.

## 2026-12-30: Scanned pages are recognised on this PC

**Decision.** Each page decides for itself: few letters, or some letters over a large picture, or letters that are no real ones, mean that its words are recognised with PaddleOCR's small models. The words are kept beside the book, not in the PDF. This replaces "No text recognition for scans".

**Why.** The owner's IELTS guide is a scan, so it had no contents, no search and no answer checking. Recognising is quicker and more exact than having a vision model copy each page, and needs no other computer.

**Trade-off.** The program grew from 19 to 70 MB. A scan of 398 pages takes about six minutes, once, with six threads and 1.3 GB of memory meanwhile. Only Latin letters. The places of single letters are worked out from their word.

**Revisit when** the owner reads books in another script, or a smaller runtime will do.

## 2026-12-30: Answers are checked against the key in a step of their own

**Decision.** "What did I get wrong?" first has Qwen fill in a table of the reader's answers and the book's, and the app writes the reply from that table. A book's answer that is not printed in the key is thrown away.

**Why.** Asked in one go, Qwen missed a wrong answer, and once made up a key it had not been given. With the table it found the one mistake in the test exercise and none on a page that was right.

**Trade-off.** Takes 3 to 12 seconds. Answers without a printed key are judged by Qwen alone.

**Revisit when** a larger model runs on the laptop.

## 2026-12-29: Two themes, no voice

**Decision.** Only Dusk and Lo-fi, and no microphone or narrator. Book Guide had five themes and both.

**Why.** The owner: "only keep two things: dusk, which is the light mode, and the lo-fi, which is the dark mode", and "only text. No voice mode."

**Trade-off.** Dictation has to come from the desktop.

**Revisit when** the owner asks.

## 2026-12-29: Annotations are saved into the PDF

**Decision.** One file per book. Five seconds after the last edit the PDF is written anew, checked and swapped in. It refuses when another program changed the file meanwhile, and offers to save a copy.

**Why.** Annotations then travel with the book and show in every PDF app.

**Trade-off.** Books with compressed structure grow when first saved: a 21 MB one became 43 MB, because PDFium writes that structure out in full. The other eleven books tested changed by 11% or less.

**Revisit when** PDFium can write compressed object streams.

## 2026-12-29: Native Linux app in C#, GTK 4 and PDFium

**Decision.** A new program instead of wrapping the Book Guide web app: C# compiled to machine code, GTK 4 for windows, PDFium for PDFs.

**Why.** The owner asked for a native binary, "no web app", and C# for all of it if possible. PDFium is the engine in Chrome, and draws, edits and saves in one library.

**Trade-off.** Linux only, for x86-64. GTK bindings for C# lack a few calls, which are declared by hand.

**Revisit when** another processor or system is wanted.
