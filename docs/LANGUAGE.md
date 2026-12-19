# Local speech and translation

Open **Manage Local Models**, or go to Settings › Tools › Local models and runtimes. All optional downloads start with a user action. Strict offline mode blocks the model download button. You can import local files and configure trusted executables in either mode. These files and runtimes are excluded from the installer. No subscription is required.

## Dictation

1. Extract a compatible CPU build of [whisper.cpp](https://github.com/ggml-org/whisper.cpp/releases) to a stable local folder. Keep the runtime libraries together. Select whisper-cli.exe and save.
2. Import a compatible GGML .bin model or use Get a model. The model list shows size, source, license, hardware and checksum. The small English model is English-only. The multilingual model supports automatic detection. [Model files and upstream license](https://huggingface.co/ggerganov/whisper.cpp).
3. Run **Dictate Text** and hold the button or focus it and hold Space. Release to transcribe. Stop, Escape or losing focus during recording cancels capture. Review and edit before copying or inserting. Windows microphone privacy settings apply. You can also transcribe a local 16 kHz mono PCM WAV file.
4. Under Edit styles set punctuation, prefix, suffix and single-pass correction pairs such as `luminous=Lumen`. Styles and corrections are local preferences. Do not put secrets in them.

Lumen uses a separate microphone process with an in-memory stream. The supported CLI reads audio from stdin and writes text to stdout. Use a trusted version supporting `-otxt -of - -f -`. No transcript is saved by this command. Capture has a 256 MiB in-memory audio safety limit, transcription has a two-hour processing deadline, and there is no per-word quota. The device remains closed until requested. Windows version, audio driver, accessibility provider and foreground permissions affect recording and insertion. Verify the previous app before pasting.

## Translation

Lumen runs a local Python worker for [Argos](https://github.com/argosopentech/argospm-index) language packs that use SentencePiece and CTranslate2 on CPU. The worker reads model data only. It does not run Python from model archives or load the included Stanza pickle files. It splits long passages by sentence and bounded token groups. Translation quality varies and unexpected language detection is possible. Direct translation pairs only.

On a Windows x64 machine with CPython 3.14, create an isolated environment from the root of the extracted app. The pip installation contacts PyPI. The lock includes hashes of the Windows x64 wheels used for testing.

```powershell
python -m venv "$env:LOCALAPPDATA\Lumen\translation"
$python = "$env:LOCALAPPDATA\Lumen\translation\Scripts\python.exe"
& $python -m pip install --only-binary=:all: --require-hashes -r workers/requirements-win314.lock
```

For a disconnected machine use `pip download --only-binary=:all: --require-hashes -r workers/requirements-win314.lock -d wheels` on an online machine of the same architecture and Python version. Transfer the wheels and add `--no-index --find-links wheels` to the install command. Other Python versions can try requirements.txt if all required binary packages are available.

Select that environment's python.exe and save. Import a trusted .argosmodel or review an available English-to-Spanish download. Check each model's own license and training data terms. The pack author does not always include a clear model license. No model is redistributed here.

Open **Translate Text**, type text or press Ctrl+K to read selected or clipboard text, select source and target and press Translate. Available targets follow the installed pairs. Swap uses the translated text when available and requires the reverse pair. Stop cancels the worker. Ctrl+Enter copies a result and Ctrl+Shift+Enter inserts it after preview.

## Developer verification

The optional integration suite uses .tools/local/whisper/Release/whisper-cli.exe (tested build b5907), ggml-tiny.en-q5_1.bin, en-es.argosmodel, a local translation virtual environment named translation and test-speech.wav under .tools/local. Set LUMEN_TEST_TRANSLATOR to override the Python path. The test speech should include “Windows” and “speech recognition”. The verification command is `./build.ps1 test -Options local,language`. No microphone capture is part of this test.

## Runtime packages and local chat

From **Manage Local Models**, open the runtime you need. Select an existing executable with its libraries, or import an original Windows x64 CPU archive. Package details shows the exact URL, size and SHA-256. Lumen checks the pinned archive before extraction. This preview supports [whisper.cpp b5907](https://github.com/ggml-org/whisper.cpp/releases/tag/b5907) and [llama.cpp b13418](https://github.com/ggml-org/llama.cpp/releases/tag/b13418). The optional GitHub download appears when strict offline mode is off and requires review. Python remains a separate installation. Disconnecting a Lumen-managed runtime offers removal of its files and retains the models.

After importing a compatible GGUF model, choose Model default or Precise in local model settings. Precise uses zero temperature and a repetition penalty to reduce variation and repeated text. Open **AI Chat** and choose the local model. Type a question, review any attached context, then send. Ctrl+K lists commands. For a temporary draft type `ai ` followed by a question in the launcher. Opening that result does not send it. Test the local adapter with the inference option and the verified runtime and SmolLM2 fixture in .tools/local. The gallery also exercises the chat interface when LUMEN_TEST_CHAT_PACKAGE points to that directory.
