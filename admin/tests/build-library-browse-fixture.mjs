import { build } from 'esbuild';
import { mkdir, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const admin=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'..'),out=path.resolve(admin,'../local/admin-library-browse-fixture');
await mkdir(out,{recursive:true});
await build({entryPoints:[path.join(admin,'tests/library-browse.fixture.jsx')],outfile:path.join(out,'fixture.js'),bundle:true,format:'iife',jsx:'automatic',define:{'process.env.NODE_ENV':'"production"'}});
await writeFile(path.join(out,'index.html'),'<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'self\'; style-src \'self\' \'unsafe-inline\'; connect-src \'none\'"><title>Synthetic library browsing checks</title><link rel="stylesheet" href="fixture.css"></head><body><div id="root"></div><script src="fixture.js"></script></body></html>');
console.log(out);
