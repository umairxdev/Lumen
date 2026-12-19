# Developer Tools

Search **Developer Tools** or open an individual command such as **Format JSON** directly. Type into Input, paste a value, or press **F2** to use a sample. Results update locally. Nothing is sent to an online converter.

![Formatting JSON in Lumen](screenshots/Developer-JSON.png)

| Task | Shortcut |
| --- | --- |
| Choose another tool | Ctrl + P |
| Use clipboard text or read selected text from the previous app | Ctrl + Shift + V or Ctrl + Shift + S |
| Jump to a reported JSON error | Ctrl + G |
| Copy the entire result | Ctrl + Enter |
| Insert into the previous app when available | Ctrl + Shift + Enter |
| Reverse a supported conversion | Ctrl + R |
| Use the result as input | Ctrl + U |
| Refresh a generated UUID or current timestamp | F5 |
| See all available actions | Ctrl + K |

## The 20 commands

- **Format JSON**, **Validate JSON**, **Minify JSON**, **JSON string escape** and **JSON string unescape**. Unescape expects a quoted JSON string. Error navigation accounts for multibyte text.
- **CSV to JSON** and **JSON to CSV**. Use a unique header for each CSV column and quote cells containing commas, double quotes or line breaks. CSV values become strings. For the reverse direction, supply an array of flat objects with matching fields. Inspect formulas in untrusted data before opening it in a spreadsheet.
- **Base64 encode** and **Base64 decode** use UTF-8 text. **URL encode** and **URL decode** operate on a single component. **HTML encode** and **HTML decode** work on entities as plain text.
- **Sort lines** ignores case. **Remove duplicate lines** keeps the first instance and treats case as significant.
- **New UUID** generates a version 4 identifier. **SHA-256** and **SHA-512** produce a hexadecimal digest of the input text, including its line endings.
- **Timestamp** accepts Unix seconds, milliseconds or a date. An empty input gives the current Unix time. **Convert Color** accepts HEX, RGB and HSL.

Input is bounded at two million characters. Results above 65,536 characters show a partial preview. **Copy result** takes the complete value up to the eight-million-character output limit. Tables are limited to 512 columns and 100,000 cells. Line tools accept up to 100,000 lines. Selecting text from another app and inserting results can use or change the Windows clipboard. Verify the destination before insertion.
