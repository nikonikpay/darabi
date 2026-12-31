"""The three packages for WordPress (artifacts/site): python site/tools/zip-site.py
The theme's folder on the site must be called "mazesta": the preview plugin looks for that name."""
import pathlib, zipfile
root = pathlib.Path(__file__).resolve().parents[2]
out = root / 'artifacts' / 'site'
out.mkdir(parents=True, exist_ok=True)
for src, folder in (('mazesta-theme', 'mazesta'), ('mazesta-theme-preview', 'mazesta-theme-preview'), ('mazesta-connect', 'mazesta-connect')):
    target = out / f'{src}.zip'
    with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for f in sorted((root / 'site' / src).rglob('*')):
            if f.is_file():
                z.write(f, f'{folder}/{f.relative_to(root / "site" / src).as_posix()}')
    print(target, round(target.stat().st_size / 1024), 'KB')
