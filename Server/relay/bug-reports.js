'use strict';
const { randomUUID } = require('node:crypto');

const PATH = '/v1/bug-reports';
const MAX_BODY_BYTES = 4096;
const WINDOW_MS = 10 * 60 * 1000;

function configuredWebhook(value) {
  try {
    const u = new URL(value);
    if (u.protocol !== 'https:' || u.hostname !== 'discord.com' || u.port || u.username || u.password ||
        u.search || u.hash || !/^\/api\/webhooks\/[0-9]{17,22}\/[A-Za-z0-9_-]{40,150}$/.test(u.pathname)) return null;
    u.searchParams.set('wait', 'true');
    return u;
  } catch { return null; }
}

function safeMessage(s) {
  return s.normalize('NFKC')
    .replace(/[\u0000-\u0008\u000B-\u001F\u007F-\u009F\u200B-\u200F\u202A-\u202E\u2066-\u2069]/g, '')
    .replace(/@/g, '@\u200B')
    .replace(/https?:\/\/\S+|(?:https?:\/\/)?discord(?:app)?\.com\/api\/webhooks\/\S+/gi, '[link omitted]')
    .trim();
}

function createBugReportHandler({ webhook = process.env.FOUNDATION_BUG_REPORT_WEBHOOK, fetchImpl = globalThis.fetch,
                                  now = Date.now, trustProxy = process.env.FOUNDATION_BUG_REPORT_TRUST_CF === '1' } = {}) {
  const destination = configuredWebhook(webhook);
  const ipLimits = new Map();
  let global = { count: 0, until: 0 }, inFlight = 0;
  function consume(ip) {
    const t = now();
    if (global.until <= t) { global = { count: 0, until: t + WINDOW_MS }; ipLimits.clear(); }
    if (global.count >= 60) return false;
    const bucket = ipLimits.get(ip) || { count: 0 };
    if (bucket.count >= 3) return false;
    bucket.count++;
    ipLimits.set(ip, bucket);
    global.count++;
    return true;
  }
  function reply(res, status, extra = {}) {
    if (res.destroyed || res.headersSent) return;
    res.writeHead(status, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', ...extra });
    res.end(JSON.stringify({ ok: status === 201 }));
  }
  async function handle(req, res) {
    if (req.method !== 'POST') return reply(res, 405, { Allow: 'POST' });
    if (!destination || typeof fetchImpl !== 'function') return reply(res, 503);
    if (req.headers.origin || !/^application\/json(?:\s*;.*)?$/i.test(req.headers['content-type'] || '')) return reply(res, 400);
    if (Number(req.headers['content-length']) > MAX_BODY_BYTES) return reply(res, 413, { Connection: 'close' });
    const socketIp = req.socket.remoteAddress || 'unknown';
    const fromLoopback = /^(?:127\.0\.0\.1|::1|::ffff:127\.0\.0\.1)$/.test(socketIp);
    const cfIp = req.headers['cf-connecting-ip'];
    const ip = trustProxy && fromLoopback && typeof cfIp === 'string' && require('node:net').isIP(cfIp) ? cfIp : socketIp;
    if (inFlight >= 8 || !consume(ip)) return reply(res, 429, { 'Retry-After': '600' });
    inFlight++;
    try {
      const raw = await new Promise((resolve, reject) => {
        const chunks = [];
        let count = 0;
        const deadline = setTimeout(() => { reject(408); req.destroy(); }, 5000);
        const cancel = () => { clearTimeout(deadline); reject(400); };
        req.once('aborted', cancel);
        req.once('error', cancel);
        req.on('data', chunk => {
          count += chunk.length;
          if (count > MAX_BODY_BYTES) {
            clearTimeout(deadline);
            req.pause();
            reject(413);
          } else chunks.push(chunk);
        });
        req.once('end', () => { clearTimeout(deadline); resolve(Buffer.concat(chunks)); });
      });
      let x;
      try { x = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(raw)); } catch { return reply(res, 400); }
      if (!x || typeof x !== 'object' || Array.isArray(x) || Object.keys(x).length !== 2 ||
          typeof x.message !== 'string' || x.message.length > 800 ||
          typeof x.version !== 'string' || !/^[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}(?:[-+][A-Za-z0-9.-]{1,20})?$/.test(x.version))
        return reply(res, 400);
      const message = safeMessage(x.message);
      if (message.length < 8) return reply(res, 400);
      const embed = {
        title: 'Foundation bug report', description: message, color: 0xD5A451,
        fields: [{ name: 'Game version', value: x.version, inline: true }],
        footer: { text: 'Foundation • In-game report • ' + randomUUID().slice(0, 8) },
        timestamp: new Date(now()).toISOString()
      };
      try {
        const upstream = await fetchImpl(destination, {
          method: 'POST', redirect: 'error', signal: AbortSignal.timeout(6500),
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ allowed_mentions: { parse: [] }, embeds: [embed] })
        });
        if (upstream.body) await upstream.body.cancel().catch(() => {});
        if (!upstream.ok) return reply(res, upstream.status === 429 ? 429 : 502);
      } catch { return reply(res, 502); }
      return reply(res, 201);
    } catch (error) {
      return reply(res, typeof error === 'number' ? error : 400, { Connection: 'close' });
    } finally { inFlight--; }
  }
  return (req, res) => {
    if (req.url !== PATH) return false;
    void handle(req, res);
    return true;
  };
}

module.exports = { createBugReportHandler };
