#!/usr/bin/env python3
"""Identical inventory CLI contract for C, C++ and C#."""
from pathlib import Path
import subprocess
import sys
import tempfile

command = [str(Path(a).resolve()) if Path(a).exists() else a for a in sys.argv[1:]]
assert command, "Usage: test_inventory_cli.py COMMAND..."
checks = 0
with tempfile.TemporaryDirectory(prefix="inventory-cli-") as tmp:
    root = Path(tmp)
    (root / "monedas.txt").write_bytes(b"euro\n5\n3\n1\n")
    stock = root / "stock.txt"
    huge = 10**80
    original = f"euro\n-1\n{huge}\n20\n".encode()
    stock.write_bytes(original)

    def call(*args, expected=None, code=0, unchanged=True):
        global checks
        before = stock.read_bytes()
        result = subprocess.run(command + list(args), cwd=root, text=True,
                                capture_output=True, timeout=30)
        assert result.returncode == code, (args, result.returncode, result.stderr, result.stdout)
        if expected is not None:
            assert result.stdout == expected, (args, result.stdout, expected)
        if unchanged:
            assert stock.read_bytes() == before, (args, "stock changed")
        checks += 1
        return result.stdout

    summary = (f"Moneda=euro Denominaciones=3 Min=1 Max=5 Piezas={huge+20} "
               f"ValorCentimos={3*huge+20}\n")
    call("--summary", "EUR", expected=summary)
    call("--summary", "euros", expected=summary)
    call("--summary", "missing", code=2)
    call("--summary", code=2)
    call("--history", expected="")
    lines = [f"entry-{i}" for i in range(1050)] + ["x"*5000, "", "last"]
    (root / "historial.txt").write_bytes("\r\n".join(lines).encode())
    for limit in (1, 3, 1000):
        call("--history", "--tail", str(limit), expected="\n".join(lines[-limit:])+"\n")
    call("--history", expected="\n".join(lines[-100:])+"\n")
    for invalid in ("0", "1001", "-1", "1x", "99999999999999999999999999", ""):
        call("--history", "--tail", invalid, code=2)
    call("--history", "--tail", code=2)
    call("--snapshot-stock", "backup.txt")
    assert (root / "backup.txt").read_bytes() == original
    call("--snapshot-stock", "stock.txt", code=2)
    call("--snapshot-stock", code=2)
    call("--restore-stock", code=2)
    call("--specific", "EUR", "01,00,0", "0,0,05", expected=(
        "OK moneda=euro total_centimos=5\n5 recibido=1 entregado=0 stock=0\n"
        f"3 recibido=0 entregado=0 stock={huge}\n1 recibido=0 entregado=5 stock=20\n"))
    for counts in ("1,0", "1,0,0,", "1, 0,0", "1,,0", "1,-1,0", "1,0,0,0"):
        call("--specific", "euro", counts, "0,0,5", "--specific-stock", code=2)
    call("--specific", "euro", "1,0,0", "0,0,4", "--specific-stock", code=2)
    call("--specific", "euro", "5,0,0", "0,0,25", "--specific-stock", code=2)
    call("--specific", "euro", "1,0,0", "0,0,5", "--specific-stock", unchanged=False,
         expected=("OK moneda=euro total_centimos=5\n5 recibido=1 entregado=0 stock=1\n"
                   f"3 recibido=0 entregado=0 stock={huge}\n1 recibido=0 entregado=5 stock=15\n"))
    call("--summary", "euro", expected=(f"Moneda=euro Denominaciones=3 Min=1 Max=5 "
                                        f"Piezas={huge+16} ValorCentimos={3*huge+20}\n"))
    (root / "bad.txt").write_bytes(b"euro\n1\n")
    call("--restore-stock", "bad.txt", code=2)
    call("--restore-stock", "backup.txt", unchanged=False)
    assert stock.read_bytes() == original
    call("--summary", "euro", expected=summary)
print(f"PASS: {checks} inventory CLI contract checks")
