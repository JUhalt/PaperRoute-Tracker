## AI assistant

PaperRoute is complete without AI. An optional assistant can save you time on a few tasks, using Claude with your own Anthropic key, or a model on your own computer. It is off until you turn it on, and while it is off PaperRoute shows no command that uses it. It shows what it will send before it sends it, and nothing in your library changes until you accept a suggestion.

### Turn it on

Check **Turn on the AI assistant** under **AI assistant** in Settings, choose where it runs, and choose **Save**; [Settings](settings.md) says each step, the keys and **Test Connection**. Its commands then appear on the pages they belong to. While **Work offline** is on they are dimmed, with the reason under them, a model on this computer included.

### Before Sending

Each of the assistant's panels shows what it will send, and to whom, from the start. When the text goes to a service elsewhere, the panel then asks every time, under the heading **Before Sending**:

- Its first line names the service and its address, such as "PaperRoute will send this to Claude at api.anthropic.com, using your Anthropic key:".
- **What will be sent** is the exact text: PaperRoute's instructions for the task, then yours. Read it with the mouse or the keyboard; a long one scrolls in its box.
- **Send** sends it. **Cancel**, or **Esc**, goes back with your text as you typed it, and the panel says "Nothing was sent." The keyboard starts on **Cancel**.
- **Don't ask again before...** stops the question for this one task and this one service, and keeps the choice in your settings. **Forget Don't Ask Again Choices** in Settings undoes every such choice.

A model on this computer is not asked about, because nothing leaves the computer. If you turn **Work offline** on, or change the assistant in Settings, while a panel asks, nothing is sent and the panel goes back to your text.

While the assistant answers, **Stop** or **Esc** ends it. After a stop or a problem the panel says what happened and that nothing was changed, and your text is still there for another try.

### Read author instructions

On [Journals](journals.md), open a journal, or start a new one, and choose **Read Author Instructions...** under its **Readiness Checklist**. The assistant reads the part of the journal's instructions you paste and proposes requirements for the checklist. You can open it with changes to the journal that are not saved; they stay.

1. **Open the author instructions** opens the journal's own page in your browser, when the journal has that link. PaperRoute never reads the page itself.
2. Type the **Article type** if you like, such as "Research article", so that requirements only for other types are left out.
3. Copy the part of the page that lists what to prepare, and paste it into **Paste the author instructions**. One reading takes up to 20,000 characters, so paste one section at a time.
4. Choose **Read Instructions**, and answer **Before Sending** if it asks.
5. Check the requirements in the list. **Space** checks or clears the selected one, and the arrow keys move. Under the list you can change the selected requirement's wording, its category, and whether it is **Required**. In those boxes, **Enter** keeps the change and goes back to the list, and **Esc** takes back what you just typed. **From the text** shows the sentence it came from, and **The instructions** shows the whole text you sent with that sentence selected.
6. Choose **Add Requirements**; the button says how many. Only the checked ones join the end of the checklist, with their sentence as their instructions, and marked as AI suggestions.
7. Choose the journal's **Save** to keep them. The journal's **Cancel** drops them, like anything else you changed there.

Each requirement says what PaperRoute found when it checked it against your text:

- **In the text**: its sentence is there, word for word.
- **Numbers differ**: a number in the requirement is not in its sentence. Correct the requirement, or leave it out.
- **Not in the text**: its sentence is not in your text, so it may be invented. Look at the journal's page before you add it.
- **Already listed**: the checklist has a requirement with this title.

Only those in the text start checked. **Read Again** goes back to your text, and **Cancel**, or **Esc**, closes the panel and adds nothing. The assistant can be wrong and can miss requirements, including ones on other pages, so read the journal's instructions too.

### Draft a cover letter

Open a manuscript's **Readiness & Packets** section and choose **Draft Cover Letter...** on its first card. The assistant drafts a starting point for the letter to the editor, and you rewrite it. The button is there only while the assistant is turned on.

1. The panel opens with the page's own details as they are now, saved or not: **Journal**, **Title**, **Keywords**, **Type of work** and **Abstract**. When the journal is in your Journal Library, one line under it shows what the library says about it, such as "Open access". A change you make here is for this letter only; it never reaches the manuscript.
2. Read **What Draft will send**: it is the exact text, and it follows what you type.
3. Choose **Draft**, and answer **Before Sending** if it asks. **Draft** needs a title.
4. The letter opens in a box, ready to edit. It is an AI suggestion: check every sentence, and fill in the parts in [brackets], such as the editor's name.
5. Choose **Copy** to put the letter on the clipboard, or **Save As...** to keep it as a text or Markdown file. If the file cannot be written, the panel says why, and the letter stays.

**Draft Again** drops this letter and goes back to the details as you left them. **Close** closes the panel.

PaperRoute keeps the letter nowhere, and never adds it to the manuscript or to a packet; to put a saved letter in a [submission packet](packets.md), add its file there. So a letter you changed is yours to keep: **Esc** does not close it until you copy or save it, and the page's **Save** and leaving the page stop to tell you. **Close** and **Draft Again** drop it without asking.

<!-- == Read Decision Letter and Suggest a Starting Point (#422, build 7, ASSISTLETTERS) == -->

### Read a decision letter

When a journal's decision arrives, the assistant can read the letter you paste and fill in the decision, its dates and the reviewers' comments for you to check. Open the manuscript, choose **Submissions**, select the submission, and choose **Read Decision Letter...** under **+ Add Decision** on **Editorial History**.

1. Paste the letter into **Paste the decision letter**. One reading takes up to 60,000 characters, so paste a very long letter in parts, such as one reviewer at a time.
2. Choose **Read Letter**, and answer **Before Sending** if it asks.
3. Look at what the assistant read: the decision and the sentence it comes from, the letter's date, and the revision deadline. The dates are worked out on your computer from what the letter says. Set the **Revision round** these comments belong to.
4. Check the comments in the list. **Space** checks or clears the selected one, and the arrow keys move. Under the list you can correct the **Reviewer** and the comment itself, over the letter with the comment's words selected. **Enter** in the **Reviewer** box goes back to the list, and **Esc** takes back what you just typed in a box.
5. Choose **Add Decision...**; the button says how many comments go with it. The decision's form opens, filled in from the letter, with **What the decision letter says** over it. Nothing is added yet. If the letter does not state its decision plainly, you choose it. A deadline the letter gives as a period, such as 60 days, moves with the decision date when you correct it, until you set a deadline yourself. The letter itself is in the notes.
6. Choose **Add Decision** in the form. The decision and the checked comments are added together, or neither is, and **Reviewer Responses** opens at the first comment. **Cancel** goes back to the comments, with every change you made there.
7. Choose the page's **Save** to keep them; **Discard** drops them.

Each comment says what PaperRoute found when it looked for it in your letter:

- **In the letter**: its words are there.
- **Not found in the letter: check it**: it may be invented or reworded. Compare it with the letter before you check it.
- **Already in the matrix**: the submission has this comment from this reviewer.

Only those in the letter and not yet recorded start checked. **Read Again** goes back to your letter, and **Cancel**, or **Esc**, closes the panel and adds nothing. The panel stays with its submission: it is not shown under another one, and saving or discarding the page's changes leaves it open. PaperRoute does not ask about it when you leave the page, as nothing in it is in your library yet.

#### For a decision you recorded already

On **Reviewer Responses**, choose **Add from Letter...** beside **Add Comment...**. It is off until the submission has a decision. The steps are the same, with these differences:

- When the submission has one decision, the letter starts as that decision's notes, as the letter may be there already. Look at the text before you choose **Read Letter**: your own notes there would be sent too.
- After reading, choose the **Editorial decision** the comments belong to; an only one is chosen for you. The decision itself is not changed.
- **Add Comments** adds the checked comments to the list, all or none, and shows the first of them under **All statuses**. If PaperRoute cannot add them, it says why, and your changes stay.

### Suggest a starting point

The assistant can draft a first reply to one reviewer comment, for you to rewrite. On **Reviewer Responses**, open the comment with **Edit...**, or start one with **Add Comment...**, and choose **Suggest a Starting Point...** under **Response draft for the journal**. The comment, or your planned action, must have text.

1. The panel opens and asks the assistant at once. **Before Sending** shows the exact text first when it asks. If you chose not to be asked again, or the model runs on this computer, the text goes when you press the button, and **What was sent** shows it with the answer.
2. Rewrite the suggestion in **AI suggestion to edit**. Words in square brackets, such as [describe the change], are places the assistant left for you. **Enter** is a new line there, and **Esc** takes back what you just typed.
3. Choose **Use as Draft**. If the response has text already, choose **Add Below** to keep it with the suggestion under it, or **Replace Draft** to put the suggestion in its place. Text you typed in the response while the panel was open is kept above the suggestion, unless you choose **Replace Draft**.
4. The keyboard goes to the response, at the beginning of the suggestion, and a line under it says that the reply began as an AI suggestion. Edit it as you like.
5. Choose **Save Comment**, and then the page's **Save**. **Cancel** in the comment's editor, or **Discard**, drops it.

**Try Again** asks for another suggestion, with the comment as it is now. **Cancel**, or **Esc**, closes the panel and leaves the response as it was; so does closing the comment's editor. If you changed the suggestion and have not used it, **Save Comment** and the page's **Save** stop first, so that your words are not lost: use the suggestion, or close it.

Only the **Reviewer**, the comment and the planned action are sent. Your draft response, the location and your working notes are not.

<!-- == end of ASSISTLETTERS == -->

### What is never sent

Only the text you see in **What will be sent** goes, and it goes only to the service you chose. Your files, your author list, your working notes, and the rest of your library are never sent. What does go depends on the task:

- **Read Author Instructions** sends the text you paste, and the article type if you give one. Nothing from the journal's own record goes: not its name, not its notes, and not the requirements you already have.
- **Draft Cover Letter** sends the journal's name, its line of facts from your Journal Library, the title, the type of work, the keywords and the abstract, as the panel shows them. You can clear or change all of them in the panel before you send, except the type of work, which is the page's. Your notes on the journal or on the manuscript do not go.
- **Read Decision Letter** and **Add from Letter** send the text in the letter's box. **Add from Letter...** starts with the notes of the submission's only decision there, and what you leave in the box is sent. A decision letter often names you, the editor and your manuscript, and it goes as you paste it, so take out anything you do not want to send.
- **Suggest a Starting Point** sends the comment's reviewer, the comment and your planned action. Your draft response, the location and your working notes do not go.

Your key goes only to its own service, with the request. PaperRoute never shows it, and it is not in the text that is sent, in backups, in exports, or in Diagnostics.
