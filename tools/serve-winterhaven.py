"""Run after node tools/build-playground-wasm.mjs."""
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

class Handler(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map,
                      ".mjs": "application/javascript", ".wasm": "application/wasm"}

if __name__ == "__main__":
    bundle = Path(__file__).resolve().parents[1] / "artifacts/playground-wasm"
    if not (bundle / "winterhaven.html").exists():
        raise SystemExit("Run node tools/build-playground-wasm.mjs first.")
    with ThreadingHTTPServer(("127.0.0.1", 8877), partial(Handler, directory=str(bundle))) as server:
        print("http://127.0.0.1:8877/winterhaven.html", flush=True)
        server.serve_forever()
