#!/usr/bin/env python3
import json

path = r'D:\.Programm\UnitySave\DarkCrossoardOfDesteny\opencode.json'

with open(path, 'r', encoding='utf-8') as f:
    content = f.read()

# Replace the stray ",\n  \"mcp\": with just "\n  \"mcp\":"
# The problematic pattern is: after "  ],\n" there's ",\n  \"mcp\":"
# We need to remove the ",\n" that's on its own line

old = '  ],\n,\n  "mcp":'
new = '  ],\n  "mcp":'

print(f"Looking for pattern: {repr(old)}")
print(f"In content: {old in content}")

if old in content:
    content = content.replace(old, new)
    print("Fixed stray comma")
else:
    print("Pattern not found directly, searching alternatives...")
    # Maybe the indentation is different
    # Let's find the line with just comma
    lines = content.split('\n')
    for i, line in enumerate(lines):
        if line.strip() == ',' and i > 0 and i < len(lines) - 1:
            print(f"Found stray comma at line {i+1}: {repr(line)}")
            # Check context
            if i > 0:
                print(f"  Previous line {i}: {repr(lines[i-1])}")
            if i < len(lines) - 1:
                print(f"  Next line {i+2}: {repr(lines[i+1])}")

with open(path, 'w', encoding='utf-8') as f:
    f.write(content)

# Verify JSON is still valid
with open(path, 'r', encoding='utf-8') as f:
    obj = json.load(f)
    print("JSON valid! Top-level keys:", list(obj.keys()))