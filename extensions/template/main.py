"""Lumen v1. Accept data from JSON. Do not execute user input."""
import json
import sys

def main():
    request = json.load(sys.stdin)
    print(request["arguments"]["text"])

if __name__ == "__main__":
    main()
