import test from "node:test";
import assert from "node:assert/strict";
import { handle } from "../src/index.js";

const KEY = "ABCD1234-ABCD1234-ABCD1234-ABCD1234";
const MID = "0b1f6c1e-2f3a-4c55-9d3e-5a1b2c3d4e5f";
const NOW = 1_800_000_000_000;

const pair = await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
const env = {
  GUMROAD_PRODUCT_ID: "PROD",
  FREE_PRODUCT_ID: "FREE",
  PRO_PRODUCT_ID: "PRO",
  TRIAL_PRODUCT_ID: "TRIAL",
  SIGNING_KEY_JWK: JSON.stringify(await crypto.subtle.exportKey("jwk", pair.privateKey)),
};

function req(body, { method = "POST", path = "/v1/license" } = {}) {
  return new Request("https://example.test" + path, {
    method,
    body: method === "POST" ? (typeof body === "string" ? body : JSON.stringify(body)) : undefined,
  });
}
const good = { licenseKey: KEY, machineGuid: MID, mode: "activate" };

// product_id ごとに応答を返す Gumroad の模擬。calls に呼ばれた内容を残す。
function gumroad(byProduct) {
  const calls = [];
  const fn = async (_url, init) => {
    const f = Object.fromEntries(init.body);
    calls.push(f);
    const r = byProduct[f.product_id] ?? NOT_FOUND;
    return new Response(JSON.stringify(r.body), { status: r.status ?? 200 });
  };
  fn.calls = calls;
  return fn;
}
// Gumroad が「この商品にそのキーは無い」と答えるときの応答。
const NOT_FOUND = { body: { success: false, message: "That license does not exist for the provided product." }, status: 404 };
const okBody = (extra = {}, uses = 1) => ({
  success: true, uses, purchase: { email: "a@example.com", purchaser_id: "p123", ...extra },
});
const b64uToBytes = (s) => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/")), (c) => c.charCodeAt(0));

const payloadOf = (token) => JSON.parse(new TextDecoder().decode(b64uToBytes(token.split(".")[0])));

async function verifies(token) {
  const [p, s] = token.split(".");
  return crypto.subtle.verify({ name: "ECDSA", hash: "SHA-256" }, pair.publicKey,
    b64uToBytes(s), new TextEncoder().encode(p));
}

test("有効なキーに、検証できる署名つきのトークンを返す", async () => {
  const g = gumroad({ PROD: { body: okBody() } });
  const res = await handle(req(good), env, g, NOW);
  assert.equal(res.status, 200);
  const j = await res.json();
  assert.equal(j.success, true);
  assert.equal(j.edition, "subscription");
  assert.equal(j.isTrial, false);
  assert.equal(j.expiresAt, NOW / 1000 + 7 * 86400);
  assert.equal(await verifies(j.token), true);
  const payload = payloadOf(j.token);
  assert.deepEqual(payload, { mid: MID, exp: j.expiresAt, ver: 1, ed: "s", uid: "p123" });
  assert.equal(b64uToBytes(j.token.split(".")[1]).length, 64);
  assert.equal(g.calls[0].increment_uses_count, "true");
});

test("改ざんしたトークンは検証に通らない", async () => {
  const j = await (await handle(req(good), env, gumroad({ PROD: { body: okBody() } }), NOW)).json();
  const [p, s] = j.token.split(".");
  const tampered = p.slice(0, -2) + (p.endsWith("AA") ? "BB" : "AA") + "." + s;
  assert.equal(await verifies(tampered), false);
});

test("refresh では利用回数を増やさず、トライアルを試さない", async () => {
  const g = gumroad({ TRIAL: { body: okBody() } });
  const res = await handle(req({ ...good, mode: "refresh" }), env, g, NOW);
  assert.equal(res.status, 403);
  assert.deepEqual(g.calls.map((c) => c.product_id), ["PROD", "FREE", "PRO"]);
  assert.ok(g.calls.every((c) => c.increment_uses_count === "false"));
});

test("本番商品に無いキーは、activate のときだけトライアル商品で照合する", async () => {
  const g = gumroad({ TRIAL: { body: okBody({}, 1) } });
  const j = await (await handle(req(good), env, g, NOW)).json();
  assert.equal(j.success, true);
  assert.equal(j.edition, "trial");
  assert.equal(j.isTrial, true); // 1.03 までのクライアント向け
  assert.equal(j.expiresAt, NOW / 1000 + 6 * 86400);
  assert.equal(payloadOf(j.token).ed, "t");
  assert.equal(await verifies(j.token), true);
  assert.deepEqual(g.calls.map((c) => c.product_id), ["PROD", "FREE", "PRO", "TRIAL"]);
});

test("フリー版のキーは、activate でも refresh でも通り、トークンの ed が f になる", async () => {
  for (const mode of ["activate", "refresh"]) {
    const g = gumroad({ FREE: { body: okBody() } });
    const j = await (await handle(req({ ...good, mode }), env, g, NOW)).json();
    assert.equal(j.success, true);
    assert.equal(j.edition, "free");
    assert.equal(j.expiresAt, NOW / 1000 + 7 * 86400);
    assert.deepEqual(payloadOf(j.token), { mid: MID, exp: j.expiresAt, ver: 1, ed: "f", uid: "p123" });
    assert.equal(await verifies(j.token), true);
  }
});

test("ed は uid より前に置く(uid に ed を入れられても、ドライバは前の本物を読む)", async () => {
  const g = gumroad({ PROD: { body: { success: true, uses: 1, purchase: { purchaser_id: '","ed":"p' } } } });
  const j = await (await handle(req(good), env, g, NOW)).json();
  const raw = new TextDecoder().decode(b64uToBytes(j.token.split(".")[0]));
  assert.ok(raw.indexOf('"ed":"s"') < raw.indexOf('"uid"'));
  assert.equal(raw.indexOf('"ed":"s"'), raw.indexOf('"ed":'));
});

test("Pro のキーは期限を 2100-01-01 にし、ed を p にする", async () => {
  const g = gumroad({ PRO: { body: okBody() } });
  const j = await (await handle(req(good), env, g, NOW)).json();
  assert.equal(j.success, true);
  assert.equal(j.edition, "pro");
  assert.equal(j.expiresAt, 4102444800);
  assert.equal(payloadOf(j.token).ed, "p");
  assert.equal(await verifies(j.token), true);
});

test("Pro は activate のとき返金・上限超過を拒否し、refresh のときは止めない", async () => {
  for (const body of [okBody({ refunded: true }), okBody({}, 101)]) {
    const g = gumroad({ PRO: { body } });
    assert.equal((await handle(req(good), env, g, NOW)).status, 403);
    const g2 = gumroad({ PRO: { body } });
    const j = await (await handle(req({ ...good, mode: "refresh" }), env, g2, NOW)).json();
    assert.equal(j.success, true);
    assert.equal(j.edition, "pro");
  }
});

test("Pro の商品はサブスクの終了を見ない", async () => {
  const g = gumroad({ PRO: { body: okBody({ subscription_ended_at: "2026-01-01" }) } });
  assert.equal((await (await handle(req(good), env, g, NOW)).json()).edition, "pro");
});

test("本番商品で返金などにより拒否したキーは、ほかの商品で照合し直さない(理由を上書きしない)", async () => {
  const g = gumroad({ PROD: { body: okBody({ refunded: true }) }, TRIAL: { body: okBody() } });
  const res = await handle(req(good), env, g, NOW);
  assert.equal(res.status, 403);
  assert.match((await res.json()).message, /返金/);
  assert.equal(g.calls.length, 1);
});

test("どの商品にも無いキーは、最初の商品の拒否理由を返す", async () => {
  const g = gumroad({});
  const res = await handle(req(good), env, g, NOW);
  assert.equal(res.status, 403);
  assert.match((await res.json()).message, /does not exist/);
});

test("Gumroad に届かなければ、次の商品は試さず 502", async () => {
  let n = 0;
  const down = async () => { n++; throw new TypeError("network"); };
  assert.equal((await handle(req(good), env, down, NOW)).status, 502);
  assert.equal(n, 1);
});

test("商品 ID が無い版は照合しない", async () => {
  const g = gumroad({});
  await handle(req(good), { ...env, FREE_PRODUCT_ID: "", PRO_PRODUCT_ID: "" }, g, NOW);
  assert.deepEqual(g.calls.map((c) => c.product_id), ["PROD", "TRIAL"]);
});

test("トライアルの使用回数が上限(5)を超えたら拒否する", async () => {
  const g = gumroad({ TRIAL: { body: okBody({}, 6) } });
  const res = await handle(req(good), env, g, NOW);
  assert.equal(res.status, 403);
  assert.match((await res.json()).message, /上限（5台）/);
});

test("返金・チャージバック・サブスク終了・使用台数超過は拒否する", async () => {
  const cases = [
    [okBody({ refunded: true }), /返金/],
    [okBody({ chargebacked: true }), /返金/],
    [okBody({ subscription_cancelled_at: "2026-01-01" }), /サブスクリプションが終了/],
    [okBody({ subscription_failed_at: "2026-01-01" }), /サブスクリプションが終了/],
    [okBody({}, 101), /上限（100台）/],
  ];
  for (const [body, re] of cases) {
    const res = await handle(req(good), env, gumroad({ PROD: { body } }), NOW);
    assert.equal(res.status, 403);
    assert.match((await res.json()).message, re);
  }
});

test("Gumroad に届かない・読めない応答は 502(一時的な失敗)", async () => {
  const down = async () => { throw new TypeError("network"); };
  assert.equal((await handle(req(good), env, down, NOW)).status, 502);
  const bad = async () => new Response("<html>", { status: 500 });
  const res = await handle(req(good), env, bad, NOW);
  assert.equal(res.status, 502);
  assert.equal((await res.json()).reason, "upstream");
});

test("不正な入力は 400、メソッドとパスの違いは 405 と 404", async () => {
  const g = gumroad({ PROD: { body: okBody() } });
  for (const body of [
    { ...good, licenseKey: "short" },
    { ...good, licenseKey: "ABCD 1234 ABCD" },
    { ...good, machineGuid: "x" },
    { ...good, mode: "other" },
    "not json",
  ]) {
    assert.equal((await handle(req(body), env, g, NOW)).status, 400);
  }
  assert.equal(g.calls.length, 0);
  assert.equal((await handle(req(null, { method: "GET" }), env, g, NOW)).status, 405);
  assert.equal((await handle(req(good, { path: "/" }), env, g, NOW)).status, 404);
});

test("secret が無い、または署名鍵が壊れているときは 500", async () => {
  const g = gumroad({ PROD: { body: okBody() } });
  assert.equal((await handle(req(good), { ...env, SIGNING_KEY_JWK: "" }, g, NOW)).status, 500);
  assert.equal((await handle(req(good), { ...env, SIGNING_KEY_JWK: "{}" }, g, NOW)).status, 500);
});

test("レート制限に掛かったら 429 を返し、Gumroad は呼ばない", async () => {
  let called = false;
  const limited = { ...env, RATE_LIMITER: { limit: async () => ({ success: false }) } };
  const res = await handle(req(good), limited, async () => { called = true; throw new Error("unreachable"); }, NOW);
  assert.equal(res.status, 429);
  assert.equal((await res.json()).reason, "rate_limited");
  assert.equal(called, false);
});
