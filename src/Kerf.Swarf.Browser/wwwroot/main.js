import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

// Avalonia listens for keys on its container, but a click doesn't give the container the keyboard focus (the focus
// stays on the page's body), so shortcuts such as Ctrl+K would never arrive. Focus it at the start and on every press
// inside it, the viewer's canvas included (the capture phase runs before the canvas stops the event).
const container = document.getElementById('out');
container.addEventListener('pointerdown', () => container.focus({ preventScroll: true }), true);
container.focus({ preventScroll: true });

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
