"""Check the Godot downloader against a disposable HTTPS origin, without external network access."""

import hashlib
import http.server
import os
from pathlib import Path
import shutil
import ssl
import subprocess
import tempfile
import threading


RUNNER = '''extends SceneTree
const Streaming = preload("res://sim/streaming.gd")


func _init():
	call_deferred("_check")


func _check():
	var cache := Streaming.new()
	var ca := X509Certificate.new()
	if ca.load("res://ca.crt") != OK:
		quit(1)
		return
	var args := OS.get_cmdline_user_args()
	var url := args[0]
	var size := int(args[1])
	var digest := args[2]
	var path := Streaming.module_path(digest)
	var invalid := await cache.download_module(root, url + "/corrupted", size, digest, ca)
	if invalid != ERR_FILE_CORRUPT or FileAccess.file_exists(path):
		quit(1)
		return
	var actual := await cache.download_module(root, url + "/valid", size, digest, ca)
	var repeated := await cache.download_module(root, url + "/valid", size, digest, ca)
	var passed := actual == OK and repeated == OK and FileAccess.get_sha256(path) == digest
	quit(0 if passed else 1)
'''


def create_certificates(folder):
    def openssl(*args):
        subprocess.run(["openssl", *args], check=True, cwd=folder, capture_output=True)

    openssl(
        "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", "ca.key",
        "-out", "ca.crt", "-days", "1", "-subj", "/CN=ApexLabQA",
        "-addext", "basicConstraints=critical,CA:TRUE,pathlen:0",
    )
    openssl(
        "req", "-newkey", "rsa:2048", "-nodes", "-keyout", "server.key",
        "-out", "server.csr", "-subj", "/CN=localhost",
    )
    (folder / "server.ext").write_text(
        "subjectAltName=IP:127.0.0.1\nbasicConstraints=critical,CA:FALSE\n"
        "extendedKeyUsage=serverAuth\n",
        encoding="ascii",
    )
    openssl(
        "x509", "-req", "-in", "server.csr", "-CA", "ca.crt", "-CAkey", "ca.key",
        "-CAcreateserial", "-days", "1", "-out", "server.crt", "-extfile", "server.ext",
    )


def test_download():
    content = b"perfis-de-pista-0123456789" * 8000
    received = []

    class Handler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            received.append(self.path)
            payload = b"X" + content[1:] if self.path == "/corrupted" else content
            self.send_response(200)
            self.send_header("Content-Length", str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)

    with tempfile.TemporaryDirectory() as directory:
        work = Path(directory)
        create_certificates(work)
        (work / "sim").mkdir()
        shutil.copyfile(Path(__file__).resolve().parents[1] / "sim/streaming.gd", work / "sim/streaming.gd")
        (work / "project.godot").write_text(
            'config_version=5\n[application]\nconfig/name="ApexDownloadQA"\n',
            encoding="utf-8",
        )
        (work / "transport.gd").write_text(RUNNER, encoding="utf-8")
        with http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
            tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            tls.load_cert_chain(work / "server.crt", work / "server.key")
            server.socket = tls.wrap_socket(server.socket, server_side=True)
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                subprocess.run(
                    [
                        os.getenv("GODOT", "godot"), "--headless", "--path", str(work),
                        "--script", "res://transport.gd", "--", f"https://127.0.0.1:{server.server_port}",
                        str(len(content)), hashlib.sha256(content).hexdigest(),
                    ],
                    env={
                        **os.environ,
                        "XDG_DATA_HOME": str(work / "data"),
                        "XDG_CONFIG_HOME": str(work / "config"),
                        "XDG_CACHE_HOME": str(work / "cache"),
                    },
                    check=True,
                    timeout=20,
                )
            finally:
                server.shutdown()
        if received != ["/corrupted", "/valid"]:
            raise AssertionError(f"Unexpected requests: {received}")
        print("Download HTTPS validado. SHA-256 incorreto recusado e cache verificado.")


if __name__ == "__main__":
    test_download()
