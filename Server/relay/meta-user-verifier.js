'use strict';

// Server-only transport for Meta's documented app-scoped user verification.
// This is deliberately not an account grant, pairing endpoint, or purchase check.
const { createHash } = require('node:crypto');
const endpoint = 'https://graph.oculus.com/user_nonce_validate';
const decimalId = /^[1-9][0-9]{0,19}$/;
const tokenChars = /^[\x21-\x7e]{1,2048}$/;
const uint64Max = 18446744073709551615n;
const isMetaId = value => typeof value === 'string' && decimalId.test(value) && BigInt(value) <= uint64Max;

function createMetaUserVerifier({ appId, appSecret, fetchImpl = globalThis.fetch, timeoutMs = 5000 } = {}) {
  const configured = isMetaId(appId) && typeof appSecret === 'string' &&
    /^[A-Za-z0-9_-]{12,256}$/.test(appSecret) && typeof fetchImpl === 'function';
  const ttl = Number.isInteger(timeoutMs) ? Math.max(1, Math.min(timeoutMs, 10_000)) : 5000;
  return async function verifyMetaUser({ userId, nonce } = {}) {
    if (!configured) return { status: 'not_configured' };
    if (!isMetaId(userId) || typeof nonce !== 'string' || !tokenChars.test(nonce))
      return { status: 'invalid_input' };
    try {
      const reply = await fetchImpl(endpoint, {
        method: 'POST',
        body: new URLSearchParams({ access_token: 'OC|' + appId + '|' + appSecret, nonce, user_id: userId }),
        redirect: 'error',
        cache: 'no-store',
        signal: AbortSignal.timeout(ttl)
      });
      if (!reply.ok) return { status: 'unavailable' };
      const result = await reply.json();
      if (result && typeof result === 'object' && !Array.isArray(result) && !Object.hasOwn(result, 'error')) {
        if (result.is_valid === true) return { status: 'verified' };
        if (result.is_valid === false) return { status: 'rejected' };
      }
      return { status: 'unavailable' };
    } catch {
      // Do not log the upstream request, response, nonce, token, or account ID.
      return { status: 'unavailable' };
    }
  };
}

function metaIdentityDigest(appId, userId) {
  if (!isMetaId(appId) || !isMetaId(userId)) return null;
  return createHash('sha256').update('foundation-meta-id-v1\0'+appId+'\0'+userId).digest('hex');
}
module.exports = { createMetaUserVerifier, isMetaId, metaIdentityDigest };
