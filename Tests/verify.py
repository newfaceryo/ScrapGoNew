"""Offline loopback integration check. Run with python -B Tests/verify.py."""
from pathlib import Path
import hashlib
import os
import shutil
import subprocess as sp
import tempfile
import threading
import queue
import secrets

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "Artifacts" / "bin" / "ScrapGo.Probe" / "Release"
DLL = "ScrapGo.Battle.dll"
ENV = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1",
           DOTNET_NOLOGO="1", DOTNET_CLI_HOME=str(ROOT / ".dotnet"))
ENV.pop("SCRAPGO_PRIVATE_PLANS", None)
FLAGS = getattr(sp, "CREATE_NO_WINDOW", 0)


def get_mono(name, version):
    explicit = os.getenv(name.upper() + "_MONO")
    directory = Path(os.getenv("ProgramFiles", "C:/Program Files")) / name / "Hub" / "Editor"
    binary = "Editor/Data/MonoBleedingEdge/bin/mono.exe"
    options = [Path(explicit)] if explicit else [directory / version / binary] + sorted(directory.glob("*/" + binary), reverse=True)
    return next((p for p in options if p.is_file()), None)


def run_group(work, title, host, clients, reference, plans=None):
    processes = []
    def launch(command):
        env = ENV.copy()
        if plans is not None:
            env["SCRAPGO_PRIVATE_PLANS"] = plans[len(processes)]
        proc = sp.Popen(command, stdout=sp.PIPE, stderr=sp.STDOUT, cwd=work,
                        creationflags=FLAGS, env=env, encoding="utf-8-sig", errors="replace")
        processes.append(proc)
        return proc

    try:
        leader = launch(host)
        started = queue.Queue()
        def port_reader():
            started.put(leader.stdout.readline().strip().lstrip(chr(0xfeff)))
        threading.Thread(target=port_reader, daemon=True).start()
        first = started.get(timeout=12)
        if not first.startswith("PORT ") or not first[5:].isdigit():
            raise RuntimeError("Listener failed: " + first)
        for client in clients:
            launch([*client, first[5:]])
        for proc in processes:
            text = proc.communicate(timeout=15)[0].strip().lstrip(chr(0xfeff))
            if reference is None:
                reference = text
            if proc.returncode or not text.startswith("OK ") or len(text)!=67 or text != reference:
                raise RuntimeError(f"{title} failed: {proc.args} -> {text}")
        print(f"PASS {title} ({len(processes)} processes)")
        return reference
    finally:
        for proc in processes:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
            proc.stdout.close()


def main():
    sp.run(["dotnet", "build", "ScrapGo.sln", "-c", "Release", "-m:1",
            "-p:UseSharedCompilation=false", "-nodeReuse:false", "--nologo"],
           cwd=ROOT, env=ENV, creationflags=FLAGS, check=True)
    managed, portable = OUTPUT / "net8.0", OUTPUT / "netstandard2.1"
    if (managed / DLL).read_bytes() != (portable / DLL).read_bytes():
        raise RuntimeError("Builds do not use the same core")
    print("Core SHA-256", hashlib.sha256((managed / DLL).read_bytes()).hexdigest())
    # Some embedded Mono releases cannot resolve non-ASCII assembly paths on Windows.
    with tempfile.TemporaryDirectory(prefix="scrapgo-proof-") as tmp:
        work = Path(tmp)
        for f in portable.glob("*.dll"):
            shutil.copy2(f, work / f.name)
        runtime = {"dotnet": ["dotnet", str(managed / "ScrapGo.Probe.dll")]}
        for engine, version in [("Unity", "2022.3.62f1"), ("Tuanjie", "2022.3.62t2")]:
            binary = get_mono(engine, version)
            if binary:
                runtime[engine] = [str(binary), "ScrapGo.Probe.dll"]
                print(engine, binary)
            else:
                print("SKIP", engine, "Mono not found")
        reference = None
        for name, cmd in runtime.items():
            result = sp.check_output([*cmd, "test"], cwd=work, env=ENV, timeout=20,
                                     creationflags=FLAGS, encoding="utf-8-sig").strip().lstrip(chr(0xfeff))
            if not result.startswith("OK ") or (reference and result != reference):
                raise RuntimeError(f"Inconsistent local run: {name} -> {result}")
            reference = result
            print("PASS", name, result)
        dotnet = runtime["dotnet"]
        a, b = runtime.get("Unity", dotnet), runtime.get("Tuanjie", dotnet)
        run_group(work, "server + two clients", [*dotnet,"server"],
                  [[*a,"client"], [*b,"client"]], reference)
        run_group(work, "direct peers", [*a,"listen"], [[*b,"join"]], reference)
        run_group(work, "direct peers, roles swapped", [*b,"listen"], [[*a,"join"]], reference)
        # Each peer receives only its own new inputs. Re-run on different engines
        # with fresh session IDs and salts but identical moves and seat order.
        rng = secrets.SystemRandom()
        def private_moves():
            return ",".join("".join(rng.sample("0011223344", 6)) for _ in range(6))
        plans = (private_moves(), private_moves())
        dynamic = run_group(work, "independent moves", [*a, "listen"], [[*b,"join"]], None, plans)
        if dynamic == reference:
            raise RuntimeError("Changed inputs did not change the transcript")
        run_group(work, "replay independent moves", [*b, "listen"], [[*a, "join"]], dynamic, plans)


if __name__ == "__main__":
    main()
