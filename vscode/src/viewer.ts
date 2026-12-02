// The viewer beside the code (docs/vscode-extension.md, part 3): a webview showing the Swarf viewer head
// (Kerf.Swarf.Show.Web, copied into viewer/ by scripts/viewer.mjs), fed scenes by message.
import * as vscode from 'vscode';
import { randomBytes } from 'node:crypto';

export class ViewerPanel {
  private panel: vscode.WebviewPanel | undefined;
  private ready = false;
  private latest: Uint8Array | undefined; // the newest scene not yet handed over: only the newest matters

  constructor(private readonly extension: vscode.Uri, private readonly log: vscode.LogOutputChannel) {}

  /** Shows a scene, opening the viewer beside the editor if it isn't open, without taking the focus. */
  show(scene: Uint8Array): void {
    this.latest = scene;
    this.open(true);
    this.flush();
  }

  /** Opens the viewer (or brings it forward). */
  open(preserveFocus = false): void {
    if (this.panel) {
      if (!this.panel.visible) this.panel.reveal(undefined, preserveFocus);
      return;
    }

    const root = vscode.Uri.joinPath(this.extension, 'viewer');
    const panel = vscode.window.createWebviewPanel('swarf.viewer', 'Swarf viewer', { viewColumn: vscode.ViewColumn.Beside, preserveFocus }, {
      enableScripts: true,
      localResourceRoots: [root],
      // The viewer's WebAssembly keeps its scene and camera while hidden, rather than starting again each time.
      retainContextWhenHidden: true,
    });
    panel.iconPath = vscode.Uri.joinPath(this.extension, 'icon.png');
    this.panel = panel;
    this.ready = false;
    panel.onDidDispose(() => {
      this.panel = undefined;
      this.ready = false;
    });
    panel.webview.onDidReceiveMessage((m: { type?: string; message?: string }) => {
      if (m?.type === 'ready') {
        this.ready = true;
        this.steer();
        this.flush();
      } else if (m?.type === 'problem' && m.message) {
        // Loud, where the maker is looking: a scene that couldn't be shown isn't left as a quiet line in a log.
        this.log.warn(m.message);
        void vscode.window.showWarningMessage(`Swarf viewer: ${m.message}`);
      }
    });
    void this.page(panel.webview, root).then(html => { panel.webview.html = html; }, (e: Error) => {
      const message = `The Swarf viewer couldn't be loaded: ${e.message}`;
      this.log.error(message);
      void vscode.window.showErrorMessage(message);
    });
  }

  dispose(): void {
    this.panel?.dispose();
  }

  /**
   * Tells the viewer how the mouse moves the view, from the settings swarf.viewer.navigation and swarf.viewer.trackpad:
   * on opening and whenever they change. A preset it hasn't got comes back as a problem, shown as a warning.
   */
  steer(): void {
    if (this.panel && this.ready) {
      const settings = vscode.workspace.getConfiguration('swarf.viewer');
      void this.panel.webview.postMessage({
        type: 'navigation',
        preset: settings.get<string>('navigation', 'swarf'),
        trackpad: settings.get<boolean>('trackpad', false),
      });
    }
  }

  /** Runs one of the view's commands (a key VS Code reached it by): sent to the viewer, if it's open and ready. */
  command(id: string): void {
    if (this.panel && this.ready) {
      void this.panel.webview.postMessage({ type: 'view', command: id });
    }
  }

  private flush(): void {
    if (this.panel && this.ready && this.latest) {
      const scene = this.latest;
      this.latest = undefined;
      void this.panel.webview.postMessage({ type: 'scene', bytes: scene });
    }
  }

  /**
   * The head's index.html as the webview needs it (spike B): a <base> at the viewer's files, so the import map,
   * _framework/ and the styles resolve there, and a Content Security Policy letting in only those files, the import
   * map (by its nonce) and WebAssembly.
   */
  private async page(webview: vscode.Webview, root: vscode.Uri): Promise<string> {
    const html = new TextDecoder().decode(await vscode.workspace.fs.readFile(vscode.Uri.joinPath(root, 'index.html')));
    const nonce = randomBytes(16).toString('base64');
    const base = `${webview.asWebviewUri(root).toString()}/`;
    const csp = [
      `default-src 'none'`,
      `script-src ${webview.cspSource} 'nonce-${nonce}' 'wasm-unsafe-eval'`,
      `style-src ${webview.cspSource} 'unsafe-inline'`,
      `img-src ${webview.cspSource} data: blob:`,
      `font-src ${webview.cspSource} data:`,
      `connect-src ${webview.cspSource}`,
    ].join('; ');
    return html
      .replace('<head>', `<head>\n    <base href="${base}">\n    <meta http-equiv="Content-Security-Policy" content="${csp}">`)
      .replace(/<script type="importmap">/, `<script type="importmap" nonce="${nonce}">`)
      .replace(/<script type='module'/, `<script type='module' nonce="${nonce}"`);
  }
}
