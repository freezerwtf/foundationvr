'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const { createMetaUserVerifier } = require('./meta-user-verifier');
const fixture = { appId: '90001', appSecret: 'fixture_secret_12', timeoutMs: 30 };
const proof = { userId: '18446744073709551615', nonce: 'opaque+nonce/example==' };

test('Meta verification binds a fresh proof to the exact app-scoped ID without numeric rounding', async () => {
  let calls = 0;
  const verify = createMetaUserVerifier({ ...fixture, fetchImpl: async (url, req) => {
    calls++;
    assert.equal(url, 'https://graph.oculus.com/user_nonce_validate');
    assert.equal(req.method, 'POST');
    assert.equal(req.redirect, 'error');
    assert.equal(req.cache, 'no-store');
    assert.ok(req.signal instanceof AbortSignal);
    assert.equal(req.body.get('user_id'), proof.userId);
    assert.equal(req.body.get('nonce'), proof.nonce);
    assert.equal(req.body.get('access_token'), 'OC|90001|fixture_secret_12');
    return { ok: true, json: async () => ({ is_valid: true }) };
  }});
  assert.deepEqual(await verify(proof), { status: 'verified' });
  assert.equal(calls, 1);
});

test('missing configuration and invalid proof do not make requests', async () => {
  const impossible = async () => { assert.fail('No upstream request should be made'); };
  const off = createMetaUserVerifier({ fetchImpl: impossible });
  assert.deepEqual(await off(proof), { status: 'not_configured' });
  const verify = createMetaUserVerifier({ ...fixture, fetchImpl: impossible });
  for (const bad of [
    { ...proof, userId: 1 }, { ...proof, userId: '0' },
    { ...proof, userId: '18446744073709551616' }, { ...proof, userId: 'CraftzVR' },
    { ...proof, nonce: '' }, { ...proof, nonce: 'a\nb' }, { ...proof, nonce: 'a'.repeat(2049) }
  ]) assert.deepEqual(await verify(bad), { status: 'invalid_input' });
});

test('rejected, malformed, redirected, and network failure replies cannot verify an account', async () => {
  const cases = [
    [{ ok: true, json: async () => ({ is_valid: false }) }, 'rejected'],
    [{ ok: true, json: async () => ({ is_valid: 'true' }) }, 'unavailable'],
    [{ ok: true, json: async () => ({ is_valid: true, error: { message: 'fixture' } }) }, 'unavailable'],
    [{ ok: true, json: async () => { throw Error('malformed'); } }, 'unavailable'],
    [{ ok: false, status: 302, json: async () => ({ is_valid: true }) }, 'unavailable'],
    [{ ok: false, status: 503 }, 'unavailable']
  ];
  for (const [reply, status] of cases) {
    const verify = createMetaUserVerifier({ ...fixture, fetchImpl: async () => reply });
    assert.deepEqual(await verify(proof), { status });
  }
  const failure = createMetaUserVerifier({ ...fixture, fetchImpl: async () => { throw Error('fixture network failure'); } });
  assert.deepEqual(await failure(proof), { status: 'unavailable' });
});
