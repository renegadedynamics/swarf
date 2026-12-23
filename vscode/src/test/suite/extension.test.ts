// The extension in VS Code: it listens on start-up, a scene sent to it opens the viewer beside the code, and its
// commands are there.
import * as assert from 'node:assert/strict';
import { request } from 'node:http';
import * as vscode from 'vscode';
import type { SwarfApi } from '../../extension';

// An empty scene, as Kerf.Swarf.Show writes one: "SWSC", format 1, no bodies.
const empty = new Uint8Array([0x53, 0x57, 0x53, 0x43, 1, 0, 0, 0, 0, 0]);

// What a program says it uses: the extension's own version, as it takes a scene from the same one alone.
const version = (): string => vscode.extensions.getExtension('renegadedynamics.swarf')!.packageJSON.version;

function post(address: string, body: Uint8Array): Promise<number> {
  const url = new URL(address);
  return new Promise((resolve, reject) => {
    const r = request({ host: url.hostname, port: url.port, path: url.pathname, method: 'POST',
                        headers: { 'Content-Type': 'application/x-swarf-scene', 'X-Swarf-Show': version() } }, response => {
      response.resume();
      response.on('end', () => resolve(response.statusCode ?? 0));
    });
    r.on('error', reject);
    r.end(Buffer.from(body));
  });
}

const viewerTabs = () =>
  vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputWebview && t.input.viewType.endsWith('swarf.viewer'));

suite('The Swarf extension', () => {
  let api: SwarfApi;

  suiteSetup(async () => {
    const extension = vscode.extensions.getExtension<SwarfApi>('renegadedynamics.swarf');
    assert.ok(extension, 'The extension is installed.');
    api = await extension.activate();
  });

  test('it listens on 127.0.0.1 with a token in the address', () => {
    assert.ok(api.listening, 'It listens.');
    assert.match(api.listening.address, /^http:\/\/127\.0\.0\.1:\d+\/[\w-]{20,}\/scene$/);
  });

  test('a scene opens the viewer beside the code', async () => {
    assert.equal(viewerTabs().length, 0);
    assert.equal(await post(api.listening!.address, empty), 200);
    for (let i = 0; i < 50 && viewerTabs().length === 0; i++) await new Promise(r => setTimeout(r, 100));
    assert.equal(viewerTabs().length, 1);

    assert.equal(await post(api.listening!.address, empty), 200); // again: the same viewer, not another
    await new Promise(r => setTimeout(r, 500));
    assert.equal(viewerTabs().length, 1);
  });

  test('its commands are there', async () => {
    const commands = await vscode.commands.getCommands(true);
    assert.ok(commands.includes('swarf.openViewer'));
    assert.ok(commands.includes('swarf.viewerAddress'));
  });
});
