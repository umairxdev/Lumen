"""Local protocol fixture. No file, shell or network operations."""
import json
import sys

for line in sys.stdin:
    message = json.loads(line)
    method = message["method"]
    if method == "initialize":
        response = {"protocolVersion": "2025-11-25", "capabilities": {"tools": {}},
                    "serverInfo": {"name": "fixture", "version": "1"}}
    elif method == "notifications/initialized":
        continue
    elif method == "tools/list":
        response = {"tools": [{"name": "words", "inputSchema": {
            "type": "object", "properties": {"text": {"type": "string"}},
            "required": ["text"], "additionalProperties": False}}]}
    elif method == "tools/call":
        text = message["params"]["arguments"]["text"]
        response = {"content": [{"type": "text", "text": str(len(text.split()))}]}
    else:
        raise ValueError("Unknown method")
    print(json.dumps({"jsonrpc": "2.0", "id": message["id"], "result": response}), flush=True)
