import {build} from 'esbuild';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const admin=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'..');
const output=path.resolve(admin,'../local/admin-multi-fixture');await mkdir(output,{recursive:true});
await build({entryPoints:[path.join(admin,'tests/multi-library.fixture.jsx')],outfile:path.join(output,'fixture.js'),bundle:true,format:'iife',jsx:'automatic',define:{'process.env.NODE_ENV':'"production"'}});
await writeFile(path.join(output,'index.html'),`<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'none'; img-src 'none'"><title>SYNTHETIC TEST DATA — manager preview</title><link rel="stylesheet" href="fixture.css"><style>body::before{content:'SYNTHETIC TEST DATA — not your real libraries or frame';position:fixed;z-index:9999;top:0;left:0;right:0;text-align:center;padding:8px;background:#f7cd62;color:#212721;font-weight:bold}</style></head><body><div id="root"></div><script src="fixture.js"></script></body></html>`);
console.log(output);
