#!/usr/bin/env python3
"""Smoke-test the C# portable panel without writing to repository stock.txt."""
import shutil
import os
import json
import subprocess
import sys
import tempfile
from pathlib import Path

from test_stock_json_contract import blocks


def run(dll: Path, directory: Path, stdin: str):
    result = subprocess.run(
        ["dotnet", str(dll), "--gui"], input=stdin, text=True,
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, cwd=directory, timeout=25,
        env={**os.environ, "PROGVORAZ_EXCHANGE_SOURCE": "stub"},
    )
    assert result.returncode == 0, (result.returncode, result.stdout, result.stderr)
    return result.stdout


def main():
    if len(sys.argv) != 2:
        raise SystemExit("usage: test_portable_gui.py path/to/ProgVorazCs.Console.dll")
    dll = Path(sys.argv[1]).resolve(strict=True)
    with tempfile.TemporaryDirectory(prefix="progvoraz-gui-") as name:
        root = Path(name)
        for file in ("monedas.txt", "stock.txt", "rates_stub.json"):
            shutil.copy2(file, root / file)
        initial = blocks(root / "stock.txt")
        stdout = run(dll, root, "ilimitado\neuro\ncalcular\n6\nvolver\nsalir\n")
        assert "Cambio calculado: 6 centimos" in stdout, stdout
        assert blocks(root / "stock.txt") == initial, "Unlimited mode modified stock"

        stdout = run(dll, root, "limitado\neuro\ncalcular\n1\ns\nvolver\nsalir\n")
        assert "Cambio calculado: 1 centimos" in stdout, stdout
        after = blocks(root / "stock.txt")
        for coin, before in initial.items():
            expected = list(before)
            if coin == "euro":
                expected[-1] -= 1
            assert after[coin] == expected, (coin, before, after[coin])

        stdout = run(dll, root, "limitado\neuro\ncalcular\nincorrecto\n")
        assert "Importe invalido." in stdout, stdout
        assert blocks(root / "stock.txt") == after, "Invalid input modified stock"
        stdout = run(dll, root, "limitado\neuro\ncalcular\n1\nn\nlimite\n1\n=1\nn\nmodo\nilimitado\ncalcular\n6\nsalir\n")
        assert "Cambio calculado: 1 centimos; piezas=1" in stdout, stdout
        assert "Cambio calculado: 6 centimos" in stdout, stdout
        assert blocks(root / "stock.txt") == after, "Preview unexpectedly modified stock"
        stdout = run(dll, root, "snapshot\nreporte\njson\nsalir\n")
        assert "Snapshot creado." in stdout and "Reporte generado." in stdout and "JSON generado." in stdout, stdout
        assert blocks(root / "stock_snapshot.txt") == after
        assert json.loads((root / "stock_out.json").read_text())["monedas"]
        assert (root / "reporte_global.txt").stat().st_size > 0
        stdout = run(dll, root, "limitado\neuro\ncalcular\n1\ns\nsalir\n")
        changed = blocks(root / "stock.txt")
        assert changed != after
        run(dll, root, "restaurar\nn\nsalir\n")
        assert blocks(root / "stock.txt") == changed
        run(dll, root, "restaurar\ns\nsalir\n")
        assert blocks(root / "stock.txt") == after

        (root / "monedas.txt").write_text("euro\n1\ndolar\n1\n", encoding="utf-8")
        (root / "stock.txt").write_text("euro\n9\ndolar\n9\n", encoding="utf-8")
        literal = "1." + "0" * 39 + "1"
        (root / "rates_stub.json").write_text('{"EUR_USD":' + literal + '}', encoding="utf-8")
        before = (root / "stock.txt").read_bytes()
        amount = 10**40
        stdout = run(dll, root, f"convertir\neuro\n{amount}\ndolar\nn\nsalir\n")
        assert f"Destino={amount+1}" in stdout, stdout
        assert (root / "stock.txt").read_bytes() == before
        (root / "monedas.txt").write_text("euro\n5\n2\n1\n", encoding="utf-8")
        (root / "stock.txt").write_text("euro\n2\n3\n4\n", encoding="utf-8")
        before = (root / "stock.txt").read_bytes()
        stdout = run(dll, root, "limitado\neuro\ncaja\n3\n10\nn\nsalir\n")
        assert "Devolucion=7" in stdout and "Cambio calculado: 7 centimos" in stdout, stdout
        assert (root / "stock.txt").read_bytes() == before
        stdout = run(dll, root, "limitado\neuro\ncaja\n10\n3\nsalir\n")
        assert "Pago insuficiente." in stdout, stdout
        stdout = run(dll, root, "limitado\neuro\ncaja\n10\n10\nsalir\n")
        assert "Devolucion=0" in stdout, stdout
        assert (root / "stock.txt").read_bytes() == before
        stdout = run(dll, root, "limitado\neuro\ncaja\n3\n10\ns\nsalir\n")
        assert "Inventario actualizado." in stdout, stdout
        assert blocks(root / "stock.txt")["euro"] == [1, 2, 4]
        print("C# portable GUI: unlimited, limited, invalid input and EOF passed")


if __name__ == "__main__":
    main()
