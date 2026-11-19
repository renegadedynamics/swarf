// The extension's listener (docs/vscode-extension.md, part 3): where Kerf.Swarf.Show's Viewer.Show sends scenes. Plain
// Node, no VS Code, so its rules are tested on their own (src/test/listener.test.ts).
//
// Who may send: a program on this computer, never a web page. So it listens on 127.0.0.1 alone, refuses requests that
// carry an Origin (browsers add one; programs don't) or name another host (DNS rebinding), and takes only the scene's
// own content type, which a page can't send without a preflight this listener never answers. The token in the path
// (SWARF_VIEWER, set in VS Code's terminals) keeps other programs out; the plain /scene, for programs run elsewhere,
// can be refused with a setting.
import { createServer, type IncomingMessage, type Server, type ServerResponse } from 'node:http';
import type { AddressInfo } from 'node:net';

export interface ListenerOptions {
  /** The port to try first (3940 by default); if it's taken, any free one. */
  port: number;
  /** The secret in SWARF_VIEWER's path. */
  token: string;
  /** Whether /scene, without the token, is taken too: for programs run outside VS Code's terminals. */
  acceptWithoutToken: boolean;
  /** This extension's version: a Kerf.Swarf.Show of another major or minor version is refused, saying so. */
  version: string;
  /** The largest scene taken, in bytes. */
  maxBytes?: number;
  /** A scene taken: its bytes, as Kerf.Swarf.Show sent them. */
  onScene(bytes: Uint8Array): void;
}

export interface Listening {
  port: number;
  /** Whether the port asked for was taken, so another was used. */
  movedFrom?: number;
  /** The address for SWARF_VIEWER, with the token. */
  address: string;
  close(): Promise<void>;
}

export const contentType = 'application/x-swarf-scene';
const defaultMaxBytes = 512 * 1024 * 1024;

/** Starts listening, on the port asked for or, if it's taken, on a free one. */
export async function listen(options: ListenerOptions): Promise<Listening> {
  let port = 0;
  const server = createServer((request, response) => handle(request, response, options, () => port));
  let movedFrom: number | undefined;
  try {
    await start(server, options.port);
  } catch (e) {
    if ((e as NodeJS.ErrnoException).code !== 'EADDRINUSE') throw e;
    movedFrom = options.port;
    await start(server, 0);
  }

  port = (server.address() as AddressInfo).port;
  return {
    port,
    movedFrom,
    address: `http://127.0.0.1:${port}/${options.token}/scene`,
    close: () => new Promise(resolve => server.close(() => resolve())),
  };
}

function start(server: Server, port: number): Promise<void> {
  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => {
      server.off('error', reject);
      resolve();
    });
  });
}

function handle(request: IncomingMessage, response: ServerResponse, options: ListenerOptions, port: () => number): void {
  const refuse = (status: number, message: string) => {
    response.writeHead(status, { 'Content-Type': 'text/plain; charset=utf-8', Connection: 'close' }).end(message);
    request.resume(); // read and drop whatever was sent
  };

  if (request.method !== 'POST') return refuse(405, 'Send scenes with POST, as Kerf.Swarf.Show does.');
  if (request.headers.origin !== undefined) return refuse(403, 'Scenes come from programs on this computer, not from web pages.');
  const host = request.headers.host ?? '';
  if (host !== `127.0.0.1:${port()}` && host !== `localhost:${port()}`) return refuse(403, `Scenes are taken only at 127.0.0.1:${port()}.`);

  const path = (request.url ?? '').split('?')[0];
  const tokened = path === `/${options.token}/scene`;
  if (!tokened && path !== '/scene') return refuse(404, 'Not a Swarf viewer address: send to the address in SWARF_VIEWER.');
  if (!tokened && !options.acceptWithoutToken) {
    return refuse(403, 'This viewer takes scenes only at the address in SWARF_VIEWER: run the program from VS Code\'s terminal, or turn on swarf.viewer.acceptWithoutToken.');
  }

  if ((request.headers['content-type'] ?? '').split(';')[0].trim() !== contentType) {
    return refuse(415, `A scene is sent as ${contentType}, as Kerf.Swarf.Show sends it.`);
  }

  const sender = request.headers['x-swarf-show'];
  if (typeof sender !== 'string') return refuse(400, 'This scene didn\'t say which Kerf.Swarf.Show sent it.');
  if (minor(sender) !== minor(options.version)) {
    return refuse(409, `This is the Swarf extension ${options.version}, and the program uses Kerf.Swarf.Show ${sender}: use the same version of both (${minor(options.version)}.x).`);
  }

  const max = options.maxBytes ?? defaultMaxBytes;
  const length = Number(request.headers['content-length'] ?? NaN);
  if (length > max) return refuse(413, `This scene is ${mb(length)}, more than the viewer takes (${mb(max)}).`);

  const chunks: Buffer[] = [];
  let size = 0;
  let tooBig = false;
  request.on('data', (chunk: Buffer) => {
    size += chunk.length;
    if (size > max) tooBig = true;
    else chunks.push(chunk);
  });
  request.on('end', () => {
    if (tooBig) return refuse(413, `This scene is more than the viewer takes (${mb(max)}).`);
    try {
      options.onScene(new Uint8Array(Buffer.concat(chunks)));
    } catch (e) {
      return refuse(500, `The viewer couldn't take the scene: ${(e as Error).message}`);
    }
    response.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' }).end('Shown.');
  });
}

/** A version's major and minor parts ("0.2" of "0.2.1" or "0.2.0-rc.1"). */
export function minor(version: string): string {
  return version.split(/[.-]/).slice(0, 2).join('.');
}

function mb(bytes: number): string {
  return `${Math.round(bytes / 1024 / 1024)} MB`;
}
