#!/usr/bin/env python3
import json

path = r'D:\.Programm\UnitySave\DarkCrossoardOfDesteny\opencode.json'

with open(path, 'r', encoding='utf-8') as f:
    content = f.read()

# 1. Remove the "providers" block entirely
# The block is between "websearch": false, and "mcp": {
# Let's find and remove the providers section including the trailing comma

# Find "providers": { ... } and remove it plus the comma before "websearch"
# We need to match from "providers": to the closing brace, and remove the comma after it

# Strategy: find the pattern and replace
# The providers block ends with "}" and is followed by ",\n  "websearch": false,"
# We want to remove the entire providers block AND the comma after the closing brace

import re

# Remove the providers block: from "providers": { to the matching }
# and also remove the trailing comma before "websearch"

# Find and remove providers block
pattern_providers = r',?"providers"\s*:\s*\{[^}]+\}'
# But this is greedy and might match too much. Let's be more specific.

# Let's just replace the specific known section
old_providers = '''  "providers": {
    "ollama": {
      "models": {
        "qwen2.5:7b-instruct": {
          "name": "Qwen2.5 7B (local, tools)",
          "limit": {
            "context": 32768,
            "output": 4096
          }
        },
        "qwen2.5:14b": {
          "name": "Qwen2.5 14B (local, tools, slow)",
          "limit": {
            "context": 32768,
            "output": 4096
          }
        }
      }
    }
  },'''

new_providers = '''''  # removed - Ollama block, not needed for OpenCode V2

'''

# Actually, we need to remove the providers block AND adjust the websearch line
# The original had: ... "mcp": { ... },  "websearch": false, ...
# After removing providers, it should be: ... "mcp": { ... }  "websearch": false, 
# (no trailing comma after the closing brace of providers since it's removed)

# Let's just use string replacement for the known block
if old_providers in content:
    content = content.replace(old_providers, '')
    print("Removed providers block")
else:
    print("Providers block not found with exact match, trying alternative...")
    # Try with different whitespace
    pass

# Now remove the comma that was after the closing brace of providers
# The original structure had: ... "mcp": {  },  "websearch": false,
# After removal we need: ... "mcp": {  }  "websearch": false,
# Actually wait - looking at the original file structure:
# Line 50: "mcp": {
# So providers was between "websearch": false, and "mcp": {
# Let me re-examine the structure from the original read:
# Line 15: "websearch": false,
# Line 30: ],  (end of permissions)
# Line 31: "providers": {
# ...
# Line 49: }
# Line 50: "mcp": {
# So the structure is:
# "websearch": false,   <- line 15
# "permissions": [ ... ], <- lines 16-29
# "providers": { ... },   <- lines 31-49 (with trailing comma on line 49? or not)
# "mcp": { ... }          <- line 50

# Actually, from the original read output:
# 15:   "websearch": false,
# 16:   {
# ...
# 30:   ],
# 31:   "providers": {
# ...
# 49: }
# 50:   "mcp": {
# So providers block is from line 31 to 49, and line 49 has just "}" - no trailing comma.
# Then line 50 starts "mcp": {

# Wait, but the edit tool earlier tried to match:
# oldString: "websearch": false,
#   "providers": {
# and newString: "websearch": false,
# That means the original had "websearch": false, immediately followed by "providers": { on next line.

# Let me just re-read the current file and work with it.

with open(path, 'r', encoding='utf-8') as f:
    current = f.read()

print("Current file has these top-level keys:", 
      [k for k in json.loads(current).keys()])

# Let's do stepwise edits using the edit tool now
print("\n--- Now doing edits with edit tool ---")