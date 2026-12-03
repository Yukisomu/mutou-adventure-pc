import argparse
import os
import urllib.request
import zipfile


def main():
    parser = argparse.ArgumentParser(description="Download and extract Mono.Cecil 0.11.5 from NuGet.")
    parser.add_argument("--out-dir", default="build/cecil", help="Output directory for Mono.Cecil")
    args = parser.parse_args()

    cecil_dir = os.path.abspath(args.out_dir)
    if not os.path.exists(cecil_dir):
        os.makedirs(cecil_dir, exist_ok=True)
        nupkg = os.path.join(os.path.dirname(cecil_dir), "mono.cecil.nupkg")
        url = "https://api.nuget.org/v3-flatcontainer/mono.cecil/0.11.5/mono.cecil.0.11.5.nupkg"
        urllib.request.urlretrieve(url, nupkg)
        with zipfile.ZipFile(nupkg, "r") as zf:
            zf.extractall(cecil_dir)
        os.remove(nupkg)
    print(f"Mono.Cecil ready at: {cecil_dir}")


if __name__ == "__main__":
    main()
