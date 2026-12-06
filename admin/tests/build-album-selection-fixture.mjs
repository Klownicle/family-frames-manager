import { build } from 'esbuild';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const admin = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const output = path.resolve(admin, '../local/admin-ui-fixture');
await mkdir(output, { recursive: true });
await build({ entryPoints: [path.join(admin, 'tests/album-selection.fixture.jsx')], outfile: path.join(output, 'fixture.js'), bundle: true, format: 'iife', jsx: 'automatic', define: { 'process.env.NODE_ENV': '"production"' } });
await writeFile(path.join(output, 'checks.js'), await readFile(path.join(admin, 'tests/album-selection.page-checks.js')));
await writeFile(path.join(output, 'styles.css'), await readFile(path.join(admin, 'src/styles.css')));
await writeFile(path.join(output, 'index.html'), `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'none'; img-src 'none'"><title>Local album-selection checks</title><link rel="stylesheet" href="styles.css"><style>body{padding:24px}#test-tools{padding:20px;background:#f2f5ef;border:1px solid #d3ddcc;border-radius:10px;margin-bottom:24px}#test-tools li{font-size:13px;line-height:1.7}#check-summary{font-weight:600;margin-top:16px}#check-summary[data-result=pass]{color:#245b39}#check-summary[data-result=fail]{color:#943d27}@media(max-width:500px){body{padding:12px}#test-tools{padding:12px}}</style></head>
<body><section id="test-tools"><h1>Local album-selection checks</h1><p>Synthetic photos and in-memory API responses only. Network connections are blocked by this page's policy.</p><button class="primary" id="run-checks">Run local checks</button><div id="check-summary" role="status">Ready. No tests have run yet.</div><ol id="check-results"></ol></section><main id="root"></main><script src="fixture.js"></script><script src="checks.js"></script></body></html>`);
console.log(`Built static synthetic fixture: ${output}`);
