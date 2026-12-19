# Tools and skills

AI tools start off. Open Settings → AI & Dictation → Tools and skills. Allow the feature and choose individual tools. The tray menu can disable them immediately. Safe mode also blocks tool calls.

## Draft a note summary

1. Allow Find a note. In AI Chat or Quick AI press Ctrl+T and choose Find a note.
2. Type a title or a few words, approve the search and select the note. Review and edit its contents before adding them.
3. Ctrl+R previews the assembled request. Choose a local model, then press Ctrl+Enter. Optional hosted models show a separate approval for each request.

A saved chat can include attached content. Use a temporary chat when you want to avoid saving it. Text in a document, tool output or ordinary chat reply never invokes a tool. The separate **Suggest read-only steps** command sends just the typed request to a selected local model. It accepts a short structured list, checks permissions, then shows the steps for approval. Small models may return invalid suggestions. You can always choose a tool manually.

## Skills

Choose Manage saved skills from the Ctrl+T menu. A skill combines up to six ordered steps with a writing prompt. Use `{input}` for text you supply and `{previous}` for the preceding result. Those substitutions are performed once. Selecting a step lets you edit its fields, move it or remove it. When you run a skill, one declined or failed step stops the rest. Completed changes remain. Only Create a note writes to the notebook. It cannot overwrite an existing note.

A daily brief is available for steps using only local calculation and upcoming events without an input prompt. Its timer runs inside Lumen, with local wall-clock time and no Windows task registration. View the latest results by searching for **Daily Skill Results**. They stay in memory until you quit or change the tool configuration. A sleeping or closed PC can miss a run. No model, extension, MCP program or file read can be scheduled through this feature.

Optional activity history stores up to 200 timestamps, tool categories and outcomes locally. Clear these from Tools and skills → Recent activity. Arguments, output and custom tool names stay out of this log. Disabling history prevents additional entries.

## Trusted programs

The assistant cannot propose running external programs. To choose one manually, first review its code and dependencies. Strict offline mode blocks external tools. Enabled extensions must explicitly declare `tools` and provide a text command. The Text Kitchen example exposes its greeting command. Reinstalling an extension changes the grant identity.

**Import JSON** in Local MCP servers reads an `mcpServers` object up to 512 KiB. Each compatible entry has an absolute local .exe command, optionally one absolute .py, .js or .mjs script in args, and optionally type stdio. Environment values, remote endpoints and extra flags cause the whole entry to be skipped. Review each program individually before discovery. Import alone never runs a server.

Local MCP servers use [stdio](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), the [initialization handshake](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle) and [tool discovery and calls](https://modelcontextprotocol.io/specification/2025-11-25/server/tools). Choose an executable, optionally with a local Python or JavaScript entry file. Confirm the paths and SHA-256 values. Discovery itself starts the program. Only simple object schemas with text, integer, boolean or string-choice inputs and text output are supported. Server requests for model sampling, resources, callbacks and external authentication are unsupported. Discovery is limited to eight pages of compatible tools, up to 128 total, with bounded frames and execution time.

A separate process with reduced environment variables still has your Windows account's file and network access. File hashes detect a changed executable or script. They do not cover dependencies or prove that a program is safe. Follow the [MCP security guidance](https://modelcontextprotocol.io/specification/2025-11-25/basic/security_best_practices) when evaluating a server. Disconnecting a server removes its grants and leaves your files intact.

## Verification

The test suite includes simulated MCP frames, malformed proposals, a denied note creation, permission changes during review, timeout, cancellation and a prompt injection fixture. With LUMEN_TEST_PYTHON set to a Python interpreter it launches the local tests/mcp_fixture.py word counter. The optional local gallery uses a synthetic note and a real GGUF model. The resulting draft is checked for completion and lack of side effects. No particular answer quality is guaranteed.
