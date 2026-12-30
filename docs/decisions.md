# Decisions

What was chosen, why, what it costs, and when to look at it again. Newest first.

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

## 2026-12-29: No text recognition for scans

**Decision.** A scan without a text layer can be read, annotated and asked about, but its words cannot be found or selected.

**Why.** "Let's keep it very smaller in general." A recogniser would be larger than the app. Qwen sees the page as a picture, so it can still answer.

**Trade-off.** No search in such books beyond what the page studies say.

**Revisit when** the owner adds many scans without text.

## 2026-12-29: Native Linux app in C#, GTK 4 and PDFium

**Decision.** A new program instead of wrapping the Book Guide web app: C# compiled to machine code, GTK 4 for windows, PDFium for PDFs.

**Why.** The owner asked for a native binary, "no web app", and C# for all of it if possible. PDFium is the engine in Chrome, and draws, edits and saves in one library.

**Trade-off.** Linux only, for x86-64. GTK bindings for C# lack a few calls, which are declared by hand.

**Revisit when** another processor or system is wanted.
