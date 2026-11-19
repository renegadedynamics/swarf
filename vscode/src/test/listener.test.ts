// The listener's rules (docs/vscode-extension.md, part 3), in plain Node: a program on this computer may send a scene;
// a web page, another host's name, a wrong type or version, or a scene too big may not, and each refusal says why.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { request } from 'node:http';
import { createServer } from 'node:net';
import { listen, minor, contentType, type ListenerOptions, type Listening } from '../listener';

interface Reply { status: number; text: string }

function post(port: number, path: string, body: Uint8Array, headers: Record<string, string> = {}, method = 'POST'): Promise<Reply> {
  return new Promise((resolve, reject) => {
    const r = request({ host: '127.0.0.1', port, path, method, headers: { 'Content-Type': contentType, 'X-Swarf-Show': '0.2.1', ...headers } }, response => {
      const chunks: Buffer[] = [];
      response.on('data', c => chunks.push(c));
      response.on('end', () => resolve({ status: response.statusCode ?? 0, text: Buffer.concat(chunks).toString() }));
    });
    r.on('error', reject);
    r.end(Buffer.from(body));
  });
}

async function start(extra: Partial<ListenerOptions> = {}): Promise<{ listening: Listening; scenes: Uint8Array[] }> {
  const scenes: Uint8Array[] = [];
  const listening = await listen({ port: 0, token: 'secret', acceptWithoutToken: true, version: '0.2.0', onScene: b => scenes.push(b), ...extra });
  return { listening, scenes };
}

const scene = new Uint8Array([0x53, 0x57, 0x53, 0x43, 1, 0, 0, 0, 0, 0]);

test('a scene sent to the address with the token is shown', async () => {
  const { listening, scenes } = await start();
  try {
    assert.match(listening.address, new RegExp(`^http://127\\.0\\.0\\.1:${listening.port}/secret/scene$`));
    const reply = await post(listening.port, '/secret/scene', scene);
    assert.equal(reply.status, 200);
    assert.deepEqual(scenes, [scene]);
  } finally {
    await listening.close();
  }
});

test('without the token, a scene is taken only if the setting allows it', async () => {
  const open = await start();
  const closed = await start({ acceptWithoutToken: false });
  try {
    assert.equal((await post(open.listening.port, '/scene', scene)).status, 200);
    const refused = await post(closed.listening.port, '/scene', scene);
    assert.equal(refused.status, 403);
    assert.match(refused.text, /SWARF_VIEWER/);
    assert.equal(closed.scenes.length, 0);
    assert.equal((await post(closed.listening.port, '/wrong/scene', scene)).status, 404);
  } finally {
    await open.listening.close();
    await closed.listening.close();
  }
});

test('a web page can\'t send a scene, nor a request naming another host', async () => {
  const { listening, scenes } = await start();
  try {
    const page = await post(listening.port, '/secret/scene', scene, { Origin: 'https://example.com' });
    assert.equal(page.status, 403);
    assert.match(page.text, /not from web pages/);
    assert.equal((await post(listening.port, '/secret/scene', scene, { Host: `evil.example:${listening.port}` })).status, 403);
    assert.equal((await post(listening.port, '/secret/scene', scene, { 'Content-Type': 'text/plain' })).status, 415);
    assert.equal((await post(listening.port, '/secret/scene', scene, {}, 'OPTIONS')).status, 405); // no preflight answered
    assert.equal(scenes.length, 0);
  } finally {
    await listening.close();
  }
});

test('a Kerf.Swarf.Show of another version is refused, naming both', async () => {
  const { listening, scenes } = await start();
  try {
    const other = await post(listening.port, '/secret/scene', scene, { 'X-Swarf-Show': '0.3.0' });
    assert.equal(other.status, 409);
    assert.match(other.text, /extension 0\.2\.0.*Kerf\.Swarf\.Show 0\.3\.0/);
    assert.equal(scenes.length, 0);
    assert.equal(minor('0.2.0-rc.1'), '0.2');
  } finally {
    await listening.close();
  }
});

test('a scene too big is refused', async () => {
  const { listening, scenes } = await start({ maxBytes: 4 });
  try {
    const big = await post(listening.port, '/secret/scene', scene);
    assert.equal(big.status, 413);
    assert.equal(scenes.length, 0);
  } finally {
    await listening.close();
  }
});

test('a port that\'s taken moves to a free one, saying which it wanted', async () => {
  const blocker = createServer();
  await new Promise<void>(resolve => blocker.listen(0, '127.0.0.1', resolve));
  const taken = (blocker.address() as { port: number }).port;
  const { listening } = await start({ port: taken });
  try {
    assert.equal(listening.movedFrom, taken);
    assert.notEqual(listening.port, taken);
  } finally {
    await listening.close();
    blocker.close();
  }
});
