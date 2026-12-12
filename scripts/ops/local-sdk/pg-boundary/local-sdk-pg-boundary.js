#!/usr/bin/env node
'use strict';
// Wrapper entry (installed root-owned): local-sdk-pg-boundary --config <root-owned json> --reservation-id <id> --shard <name>   (no other argument is accepted)
const { execute } = require('./boundary');
const a = process.argv.slice(2);
if (a[0] !== '--config' || !a[1]) { process.stdout.write(JSON.stringify({ refused: 'ARGUMENTS_REFUSED: usage --config <file> --reservation-id <id> --shard <name>' }) + '\n'); process.exit(17); }
const r = execute(a[1], a.slice(2));
process.stdout.write(JSON.stringify(r.summary) + '\n');
process.exit(r.exit);
