"""Disassemble selected Python 3.10 code objects extracted from local Kit PYZ.

Only the bundled stdlib `opcode`/`dis` modules are executed; target Kit code is
loaded as marshal and disassembled without execution.
"""
import marshal
import sys
import types


def load_stdlib_module(name, path):
    module = types.ModuleType(name)
    sys.modules[name] = module
    with open(path, "rb") as source:
        code = marshal.load(source)
    exec(code, module.__dict__)
    return module


def walk(code, prefix=""):
    label = prefix + "." + code.co_name if prefix else code.co_name
    yield label, code
    for value in code.co_consts:
        if isinstance(value, types.CodeType):
            yield from walk(value, label)


def main():
    if len(sys.argv) != 5:
        raise SystemExit("usage: disassemble_mammotion_bytecode.py MARSHAL_FILE FUNCTION_SUFFIX OPCODE_MARSHAL DIS_MARSHAL")
    load_stdlib_module("opcode", sys.argv[3])
    dis = load_stdlib_module("dis", sys.argv[4])
    with open(sys.argv[1], "rb") as source:
        code = marshal.load(source)
    found = False
    for label, item in walk(code):
        if label.endswith(sys.argv[2]):
            found = True
            print("###", label, "line", item.co_firstlineno)
            dis.dis(item)
    if not found:
        raise LookupError(sys.argv[2])


if __name__ == "__main__":
    main()
