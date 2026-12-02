// The Swarf extension (docs/vscode-extension.md): Viewer.Show(part) in a C# program shows the part beside the code.
//
// On start-up it listens for scenes (src/listener.ts) and puts the address, with a token, in SWARF_VIEWER for VS
// Code's terminals and for .NET debug sessions, so a program run from either finds the viewer with nothing to set up.
import * as vscode from 'vscode';
import { randomBytes } from 'node:crypto';
import { listen, type Listening } from './listener';
import { ViewerPanel } from './viewer';

export const addressVariable = 'SWARF_VIEWER';

/** What the extension's tests look at. */
export interface SwarfApi {
  readonly listening: Listening | undefined;
}

export async function activate(context: vscode.ExtensionContext): Promise<SwarfApi> {
  const log = vscode.window.createOutputChannel('Swarf', { log: true });
  const viewer = new ViewerPanel(context.extensionUri, log);
  const status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 10);
  status.command = 'swarf.openViewer';
  context.subscriptions.push(log, status, { dispose: () => viewer.dispose() });
  const api: { listening: Listening | undefined } = { listening: undefined };

  // The token is kept, so terminals opened before VS Code last restarted still have the right address.
  let token = context.globalState.get<string>('swarf.token');
  if (!token) {
    token = randomBytes(18).toString('base64url');
    await context.globalState.update('swarf.token', token);
  }

  context.subscriptions.push(vscode.workspace.onDidChangeConfiguration(e => {
    if (e.affectsConfiguration('swarf.viewer.navigation') || e.affectsConfiguration('swarf.viewer.trackpad')) viewer.steer();
  }));

  const settings = vscode.workspace.getConfiguration('swarf.viewer');
  const version = (context.extension.packageJSON as { version: string }).version;
  try {
    const listening = await listen({
      port: settings.get<number>('port', 3940),
      token,
      acceptWithoutToken: settings.get<boolean>('acceptWithoutToken', true),
      version,
      onScene: bytes => {
        log.info(`A scene of ${bytes.length} bytes.`);
        viewer.show(bytes);
      },
    });
    api.listening = listening;
    context.subscriptions.push({ dispose: () => void listening.close() });
    const env = context.environmentVariableCollection;
    env.description = 'The address of the Swarf viewer, for Viewer.Show(part) in your programs.';
    env.replace(addressVariable, listening.address);
    log.info(`Listening for scenes at 127.0.0.1:${listening.port}.`);
    status.text = `$(eye) Swarf ${listening.port}`;
    status.tooltip = `The Swarf viewer listens at 127.0.0.1:${listening.port}: Viewer.Show(part) in a program run from VS Code's terminal shows it here. Click to open it.`;
    if (listening.movedFrom !== undefined) {
      // Programs run outside VS Code's terminals look at the usual port, so say plainly that they won't find it.
      const message = `Port ${listening.movedFrom} was taken, so the Swarf viewer listens at ${listening.port}. Programs run from VS Code's terminal find it; others need SWARF_VIEWER set to ${listening.address.replace(token, '<token>')}.`;
      log.warn(message);
      status.text = `$(warning) Swarf ${listening.port}`;
      status.tooltip = message;
      void vscode.window.showWarningMessage(message);
    }
    status.show();
  } catch (e) {
    const message = `The Swarf viewer couldn't listen for scenes: ${(e as Error).message}`;
    log.error(message);
    void vscode.window.showErrorMessage(message);
  }

  // .NET debug sessions get the address too, as terminals do.
  const provider: vscode.DebugConfigurationProvider = {
    resolveDebugConfiguration: (_folder, config) => {
      if (api.listening) {
        config.env = { ...(config.env as Record<string, string> | undefined), [addressVariable]: api.listening.address };
      }
      return config;
    },
  };
  for (const type of ['coreclr', 'dotnet']) {
    context.subscriptions.push(vscode.debug.registerDebugConfigurationProvider(type, provider));
  }

  context.subscriptions.push(
    vscode.commands.registerCommand('swarf.openViewer', () => viewer.open()),
    // The view's commands VS Code's keys reach (package.json's keybindings, active only while the viewer is focused, so
    // VS Code's own Keyboard Shortcuts changes them): each sends its Swarf command id to the viewer.
    ...Object.entries(viewCommands).map(([command, id]) => vscode.commands.registerCommand(command, () => viewer.command(id))),
    vscode.commands.registerCommand('swarf.viewerAddress', async () => {
      if (!api.listening) {
        void vscode.window.showErrorMessage('The Swarf viewer isn\'t listening: see the Swarf output for why.');
        return;
      }
      const choice = await vscode.window.showInformationMessage(
        `The Swarf viewer listens at 127.0.0.1:${api.listening.port}. VS Code's terminals and .NET debug sessions have its address in ${addressVariable}.`,
        'Copy the address');
      if (choice) await vscode.env.clipboard.writeText(api.listening.address);
    }),
  );
  return api;
}

/** The viewer's commands VS Code's keys reach, by their VS Code ids, each with Swarf's own id (Keys 5). */
export const viewCommands: Record<string, string> = {
  'swarf.viewer.rollLeft': 'view.roll-left',
  'swarf.viewer.rollRight': 'view.roll-right',
  'swarf.viewer.rollLeft90': 'view.roll-left-90',
  'swarf.viewer.rollRight90': 'view.roll-right-90',
  'swarf.viewer.level': 'view.level',
};

export function deactivate(): void {}
