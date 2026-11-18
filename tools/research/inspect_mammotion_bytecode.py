"""Read-only inspection of extracted Python 3.10 code objects from Mammotion Kit.

Run with a Python 3.10 interpreter. Marshal data comes from the locally installed
Mammotion Kit PYZ archive. This script does not execute the loaded code objects.
"""
import marshal
import re
import sys
import types


def walk(code, path=""):
    label = path + "." + code.co_name if path else code.co_name
    yield label, code
    for item in code.co_consts:
        if isinstance(item, types.CodeType):
            yield from walk(item, label)


def main():
    if len(sys.argv) < 2:
        raise SystemExit("usage: inspect_mammotion_bytecode.py MARSHAL_FILE [REGEX]")
    with open(sys.argv[1], "rb") as source:
        module = marshal.load(source)
    if not isinstance(module, types.CodeType):
        raise TypeError("expected a Python code object")
    pattern = re.compile(sys.argv[2] if len(sys.argv) > 2 else
                         r"bms|battery|pdt|diagnos|real.?time", re.I)
    for label, code in walk(module):
        constants = [value for value in code.co_consts if isinstance(value, str)]
        relevant = pattern.search(label) or any(pattern.search(value) for value in constants)
        if not relevant:
            continue
        print("\n###", label, "line", code.co_firstlineno)
        print("names:", ", ".join(code.co_names))
        print("strings:", " | ".join(value[:180] for value in constants if pattern.search(value))[:1000])


if __name__ == "__main__":
    main()
