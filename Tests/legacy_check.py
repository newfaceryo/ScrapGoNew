"""Optional local-only integration check. No source data or intermediate assemblies enter Git."""
import argparse
import os
from pathlib import Path
import subprocess as sp
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools/Content"))
from build_rules import render
from legacy import PILOT, audit, compile_pack, read_tables


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("directory", type=Path, help="ScrapDog Configs/MergedConfigs directory")
    args = ap.parse_args()
    tables = read_tables(args.directory)
    audit(tables, range(1, 60), 10, 1)
    audit(tables, PILOT, 10, 1)
    artifacts = ROOT / "Artifacts"
    battle = artifacts / "bin/ScrapGo.Battle/Release/netstandard2.1/ScrapGo.Battle.dll"
    if not battle.is_file():
        ap.error("run Tests/verify.py before this check")
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               DOTNET_CLI_HOME=str(ROOT / ".dotnet"), DOTNET_ADD_GLOBAL_TOOLS_TO_PATH="false")
    work = artifacts / "LegacyCheck"
    work.mkdir(exist_ok=True)
    build_and_verify(work, tables, env)


def build_and_verify(work, tables, env):
    project = work / "LegacyCheck.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><UseAppHost>false</UseAppHost>
    <BaseIntermediateOutputPath>obj/</BaseIntermediateOutputPath>
    <OutputPath>bin/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="ScrapGo.Battle">
      <HintPath>../bin/ScrapGo.Battle/Release/netstandard2.1/ScrapGo.Battle.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>
""", encoding="utf-8")
    cases, definitions = [], []
    for skill in range(1, 11):
        for np in range(1, 6):
            pack = compile_pack(tables, PILOT, skill, np)
            name = f"Imported{skill}_{np}"
            generated = render(pack).replace("class Pilot", "class " + name)
            definitions.append(generated)
            cases.append(name + ".Create")
    (work / "Imported.g.cs").write_text("\n".join(definitions), encoding="utf-8")
    (work / "Program.cs").write_text("""using System;
using ScrapGo.Battle;
class LegacyCheck
{
    static void Main()
    {
    Func<BattleRules>[] cases = { """ + ", ".join(cases) + """ };
    int turns = 0;
    foreach (var create in cases)
    {
        var start = new BattleState(create(), Practice.Seed);
        var state = start;
        while (state.Result == Outcome.Ongoing)
        {
            string a = Practice.Choose(state, Seat.A), b = Practice.Choose(state, Seat.B);
            var resolved = BattleEngine.Resolve(state, a, b);
            if (resolved.Canonical() != BattleEngine.Resolve(state, a, b).Canonical())
                throw new InvalidOperationException("Different results on retry");
            state = resolved.Next;
            turns++;
        }
        if (start.Round != 1 || start.Result != Outcome.Ongoing)
            throw new InvalidOperationException("Mutated starting state");
    }
    Console.WriteLine($"PASS legacy subset: {cases.Length} completed matches, {turns} deterministic turns");
    }
}
""", encoding="utf-8")
    flags = getattr(sp, "CREATE_NO_WINDOW", 0)
    sp.run(["dotnet", "build", str(project), "-c", "Release", "-m:1", "--nologo",
            "-nodeReuse:false", "-p:UseSharedCompilation=false", "-p:BaseIntermediateOutputPath=obj/"],
           check=True, cwd=work, env=env, creationflags=flags, timeout=180)
    summary = sp.check_output(["dotnet", str(work / "bin/LegacyCheck.dll")], cwd=work,
                              env=env, creationflags=flags, timeout=60, encoding="utf-8-sig").strip()
    if not summary.startswith("PASS legacy subset: 50 completed matches,"):
        raise RuntimeError("Unexpected result from generated rules: " + summary)
    print(summary)


if __name__ == "__main__":
    main()
