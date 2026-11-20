---
title: The chat panel
description: Design with Claude inside Swarf, using your own Anthropic API key.
sidebar:
  order: 1
---

Swarf has a chat panel where you can ask Claude to design or change the graph that is open: "make a bracket 60 mm long
with two M5 holes", or "round these edges". Claude works through the same commands you use. Its nodes appear in the graph
as it adds them, each one can be undone, and each is marked until you have looked it over.

:::note[Desktop only]
The chat panel is in the desktop app only; the web app doesn't have it. In the web app, or if you'd rather use a
Claude plan than pay per use, see [Swarf with Claude Code](/swarf/claude/claude-code/) and
[Swarf with Claude Desktop](/swarf/claude/claude-desktop/).
:::


## What it costs

The panel uses **your own Anthropic API key**, and you pay Anthropic for each message by how much it uses. This is
separate from a Claude.ai plan (Free, Pro or Max): a plan doesn't cover the API, and Anthropic doesn't allow other apps
to use a plan's allowance. If you have a plan and don't want to pay per use, Claude Code and Claude Desktop can use
Swarf instead.

As a guide, asking Opus 5.5 for a flat link (50 mm between its hole centres, 16 mm wide, two 6 mm holes, 4 mm thick,
with sizes easy to change) cost about $0.13. The panel always shows what the conversation has cost so far.

## Get an API key

1. Go to the Claude Console at [console.anthropic.com](https://console.anthropic.com) and sign in, or make an account.
2. Set up billing there, so the key can be used.
3. Create a key in the Console's API keys section, and copy it. Keys start `sk-ant-`.

Anthropic's own help covers the Console in more detail. Treat the key like a password: anyone who has it can spend
from your account.

## Open the panel and give it your key

Click the sparkles button at the top right of the window, or open the palette ([Ctrl+K](/swarf/reference/shortcuts/), or Cmd+K on a Mac) and run
**Chat with Claude**. The same button or command hides the panel again.

The first time, the panel asks for your key. Paste it in and click **Keep it and start**. If what you pasted doesn't
start `sk-ant-`, the panel says so and keeps nothing.


### Where Swarf keeps the key

Swarf keeps the key in your system's own store for secrets, never in a `.swarf` file or a settings file:

| System | Where |
|---|---|
| Windows | Windows Credential Manager, for your account (a generic credential named `Swarf/Anthropic API key`) |
| macOS | your Keychain (service `Swarf`, account `Anthropic API key`) |
| Linux | your desktop's keyring, through the Secret Service (`secret-tool`) |

On Linux without `secret-tool`, Swarf can keep the key only until it closes, and the panel says so under the box. The
panel always says where it will keep the key before you save it.

The macOS Keychain and the Linux keyring are newer and less tried than Windows'. If either refuses the key, the panel
shows the error rather than carrying on.

### Using ANTHROPIC_API_KEY instead

If you have no key stored, Swarf uses the `ANTHROPIC_API_KEY` environment variable, if it's set. A key you have stored
comes first. On Windows, Swarf also sees the variable if you set it for your account with `setx` after Swarf started;
elsewhere, set it before starting Swarf. The top of the panel says which key it's using.

### Changing or removing the key

Under the cost, at the top of the panel:

- **Change key** asks for a new key; the old one stays in use until you keep the new one, and **Cancel** goes back.
  Keeping a new key starts a new conversation.
- **Forget key** removes the stored key from the store listed above, and the panel asks for one again. A key from the
  `ANTHROPIC_API_KEY` environment variable can't be forgotten from the panel: it says it's still in use, and to remove
  the variable and restart Swarf.

If the API refuses the key, the panel says "The API key was refused": use **Change key** to enter it again.

## Talk to Claude

Type in the box at the bottom and press Enter to send (Shift+Enter starts a new line). While Claude works, a spinner
says what it is doing, and each tool it uses shows as a short line in the conversation, with the pictures it draws to
check its work. The view follows Claude's edits, so you see the model being built. If you select something yourself
while it works, the view stops following.

- **Stop** ends the message. The nodes Claude has already added stay, and undo takes them back.
- **New conversation** (the button at the top of the panel) clears the conversation and the cost, and starts again.
- Claude can see what you have selected and picked in the view, so "fillet these edges" works.

If Claude's reply is cut short, or it stops after many steps without finishing, the panel says so: ask it to carry on.

## Choose a model

The list at the top of the panel offers three models, with their list prices per million tokens:

| Model | Input | Output | Good for |
|---|---|---|---|
| Opus 5.5 (the default) | $4 | $20 | design work: the most careful |
| Sonnet 5.5 | $2 | $10 | most work, for less |
| Haiku 5.5 | $0.10 | $0.50 | cheap, quick edits |

You can change the model during a conversation; the next message uses the new one.

Under the list, the panel shows the cost so far, for example "About $0.13 so far, at Opus 5.5's list prices". It's an
estimate from the API's own usage figures, not a bill: your Console shows what you were actually charged.

## Searching the web

Claude may search the web and read pages to find real sizes, such as a motor's mounting holes, and says where each size
came from. Anthropic runs these searches. Each search costs about a cent, and is counted in the cost shown.

The globe button at the top of the panel turns the web on and off. It's on to start with. If your organisation has
turned the web tools off in the Claude Console, a request fails with a message saying so: turn them on there, or turn
the web off in the panel.

## Attach pictures and PDFs

Claude is far more accurate with a drawing or a datasheet than with a description. To show it one:

- click the paperclip and choose files,
- drop files on the panel, or
- paste a picture into the box.

Swarf takes JPEG, PNG, GIF and WebP pictures up to 7.5 MB each, and PDFs up to 30 MB. It checks each file by its
contents, and if Claude couldn't take it, says why before anything is sent. Attached files show above the box, each
with a button to take it off again. You can send attachments with no text.

Swarf can't give Claude pictures from a web page: Claude's web reading takes a page's text and PDFs, not its images.
Save the picture and attach it instead.


## Claude's changes in the graph

Every node Claude adds or changes is marked with a small sparkles mark beside its name, in the accent colour. Hover over
it for "Added or changed by an assistant. Edit it, or accept it in the inspector, to clear this."

![The graph with three nodes marked as Claude's, one selected, and the inspector showing the note and the Accept button.](../../../assets/generated/screens/assistant-marks.png)

- **Each tool call Claude makes is one undo step.** Undo (Ctrl+Z, or Cmd+Z on a Mac) takes Claude's edits back one at a
  time, just as it does yours.
- **Selecting a node only looks.** The inspector says "Added or changed by an assistant. Editing it accepts it too.",
  with an **Accept** button.
- **Editing the node** in the inspector or the graph clears its mark, as does **Accept**.
- **The palette's Accept the assistant's changes** clears every mark at once.
- **The marks are saved with the graph,** so they are still there when you open it again. Exported C# carries no marks.

Look over the marked nodes before accepting them: see
[Working well with Claude](/swarf/claude/working-well-with-claude/).

## Watch the showcase

To see what the panel does without a key, open the palette and run **Showcase: watch Claude design a link (a
recording)**. It starts a new graph (asking first if yours has unsaved changes), opens the panel and plays a real
conversation in which Opus 5.5 designs a link. Claude's words are as recorded; its edits are made again on the new graph
as you watch, so the nodes and pictures are Swarf's own. Nothing is sent and nothing is paid for, and the panel says it's
a recording. **Stop** ends it.

## What leaves your computer

When you send a message, Swarf sends it to Anthropic's API with your key: your words, your attachments, and what Claude
asks to see of the graph (its nodes as text, and pictures of the model). Nothing goes to Swarf's makers, who run no
service and never see your key.
