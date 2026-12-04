'use strict';
const http = require('node:http');
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { createBugReportHandler } = require('./bug-reports');
const route = '/v1/bug-reports';
const stub = 'https://discord.com/api/webhooks/1000000000000000000/' + 'x'.repeat(55);

async function fixture(t, options) {
  const handler = createBugReportHandler({ webhook: stub, ...options });
  const server = http.createServer((req,res) => { if (!handler(req,res)) { res.writeHead(404); res.end(); } });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  return (payload, headers = {}, path = route) => fetch('http://127.0.0.1:' + server.address().port + path, {
    method: 'POST', headers: { 'Content-Type': 'application/json', ...headers },
    body: typeof payload === 'string' ? payload : JSON.stringify(payload)
  }).then(x=>x.status);
}

test('uses a versioned Discord embed without exposing notices or user network details', async t => {
  let called = 0;
  const post = await fixture(t,{ fetchImpl: async (destination, req) => {
    called++;
    assert.equal(destination.hostname, 'discord.com');
    assert.equal(destination.search, '?wait=true');
    assert.equal(req.redirect, 'error');
    const body = JSON.parse(req.body);
    assert.deepEqual(body.allowed_mentions, {parse:[]});
    assert.equal(body.embeds[0].fields[0].value, '0.10.0');
    assert.match(body.embeds[0].description, /The floor failed/);
    assert(!body.embeds[0].description.includes('@everyone'));
    assert(!body.embeds[0].description.includes('https://'));
    assert(!req.body.includes('127.0.0.1'));
    return new Response(null,{status:204});
  } });
  assert.equal(await post({message:'The floor failed @everyone https://example.org/secret',version:'0.10.0'}), 201);
  assert.equal(called, 1);
});

test('limits invalid data, properties, and forged proxy identities', async t => {
  const valid = {message:'The floor failed!',version:'0.10.0'};
  const statuses = [];
  const post = await fixture(t,{ fetchImpl: async () => new Response(null,{status:204}) });
  statuses.push(await post({ ...valid, deviceId: 'no' }, {'cf-connecting-ip':'203.0.113.1'}));
  statuses.push(await post({ ...valid, version: 'free text not allowed' }, {'cf-connecting-ip':'203.0.113.2'}));
  statuses.push(await post(valid, {'cf-connecting-ip':'203.0.113.3'}));
  statuses.push(await post(valid, {'cf-connecting-ip':'203.0.113.4'}));
  assert.deepEqual(statuses,[400,400,201,429]);
  assert.equal(await post('x'.repeat(5000)),413);
  assert.equal(await post(valid, {origin:'https://example.org'}),400);
  assert.equal(await post(valid, {}, '/healthz'),404);
});

test('no webhook configured or upstream failure does not report success', async t => {
  const payload = {message:'The floor failed!',version:'0.10.0'};
  const disabled = await fixture(t,{webhook:'https://example.org/no',fetchImpl:() => {assert.fail('should not send');}});
  assert.equal(await disabled(payload),503);
  const failing = await fixture(t,{fetchImpl:async () => new Response(null,{status:401}) });
  assert.equal(await failing(payload),502);
});

test('trusted tunnel requests have distinct IP budgets and reset with time', async t => {
  let now = Date.now();
  const payload = {message:'The floor failed!',version:'0.10.0'};
  const post = await fixture(t,{trustProxy:true,now:()=>now, fetchImpl:async () => new Response(null,{status:204}) });
  for (let i=0;i<3;i++) assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.5'}),201);
  assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.5'}),429);
  assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.6'}),201);
  now += 600001;
  assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.5'}),201);
});

test('caps rotating IPs globally and handles upstream timeout as unconfirmed', async t => {
  const payload = {message:'The floor failed!',version:'0.10.0'};
  const options = {trustProxy:true,fetchImpl:async (_destination, request) => {
    assert(request.signal instanceof AbortSignal);
    throw new DOMException('mock timeout', 'TimeoutError');
  }};
  const post = await fixture(t, options);
  for (let i=1;i<=60;i++) assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.' + i}),502);
  assert.equal(await post(payload,{'cf-connecting-ip':'203.0.113.61'}),429);
});
