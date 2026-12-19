"""One-shot local translator for SentencePiece-based Argos packs. JSON in, JSON out."""
import json
import sys
import re
from pathlib import Path


def translate(request):
    text = request["text"]
    source = request["source"]
    target = request["target"]
    if source == "auto":
        from py3langid.langid import LanguageIdentifier, MODEL_FILE
        detector = LanguageIdentifier.from_model_file(MODEL_FILE, norm_probs=True)
        source, confidence = detector.classify(text[:8000])
        if confidence < 0.45:
            return {"error": "Language uncertain. Select the source language."}
    model = next((m for m in request["models"]
                  if m["from"] == source and m["to"] == target), None)
    if model is None:
        return {"error": f"No local pack for {source} to {target}. Choose another pair or install a model."}
    import ctranslate2
    import sentencepiece
    root = Path(model["dir"])
    encoder = sentencepiece.SentencePieceProcessor(model_file=str(root / "sentencepiece.model"))
    engine = ctranslate2.Translator(str(root / "model"), device="cpu", inter_threads=1, intra_threads=3)
    # Keep paragraphs. Never allow the runtime to silently truncate long input.
    result = []
    for line in text.split("\n"):
        segments = []
        for sentence in re.split(r"(?<=[.!?。؟])\s+", line):
            tokens = encoder.encode(sentence, out_type=str)
            for start in range(0, len(tokens), 220):
                src = tokens[start:start + 220]
                decoded = engine.translate_batch([src], beam_size=3, max_input_length=0, max_decoding_length=512)
                segments.append(encoder.decode(decoded[0].hypotheses[0]))
        result.append(" ".join(segments))
    return {"source": source, "text": "\n".join(result)}


if __name__ == "__main__":
    try:
        print(json.dumps(translate(json.load(sys.stdin))))
    except ImportError:
        print(json.dumps({"error": "Install the translation runtime dependencies in the chosen Python environment."}))
    except Exception:
        print(json.dumps({"error": "Translation failed. Check that this pack supports SentencePiece and CTranslate2 on CPU."}))
