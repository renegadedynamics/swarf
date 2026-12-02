// The viewer's WebGL2 layer (C19, A2): C# drives the drawing and each function here is one WebGL call, or a few that
// always go together. WebGL objects go back to C# as small integer handles. Each viewer has a canvas of its own, which
// Avalonia hosts; the canvas covers Avalonia's surface there (airspace), so Avalonia never sees its pointer events, and
// they are queued here for C#. C# imports this module as "SwarfGl" (BrowserViewer.LoadAsync).
//
// Nothing here calls C#. In the multithreaded build .NET runs on a worker (the "deputy" thread) and this module on the
// page's main thread, and the runtime forbids the main thread calling C# synchronously (a callback on every animation
// frame failed with "Cannot call synchronous C# methods"). So C# asks: it awaits nextFrame's promise, takes the events
// queued since with one call, and draws. The same works on one thread, in the single-threaded build.

let gl = null;           // the context being drawn into: the current canvas's
const objects = [null];  // handle → WebGL object; 0 is none
const keep = o => { objects.push(o); return objects.length - 1; };

// Pointer events, packed for C#: kind (0 down, 1 move, 2 up, 3 leave, 4 the capture lost) | button << 4 | modifiers << 8, with x and y in
// device pixels.
// On a Mac, Ctrl with the main button is the platform's right-click (8: the menu), Cmd its command key (2, as Ctrl).
const mac = /Mac|iPhone|iPad/.test(navigator.platform || navigator.userAgent || '');
const modifiers = e => (e.shiftKey ? 1 : 0) | (e.ctrlKey || e.metaKey ? 2 : 0) | (e.altKey ? 4 : 0) | (mac && e.ctrlKey ? 8 : 0);
// Buttons: 0 left, 1 middle, 2 right, 3 a mouse's back, 4 its forward (the camera's history, as on the desktop); any other
// (a pen's eraser) is 15, which C# ignores, never taken for the right button (BrowserPointer).
const button = e => e.button >= 0 && e.button <= 4 ? e.button : 15;
// The back and forward buttons are the view's: the browser's own Back would leave the app. Chrome goes back on the
// release, so every event of theirs is stopped.
const history = e => e.button === 3 || e.button === 4;

// Four numbers an event, for takeEvents: 0, the packed pointer code, x, y; or 1, x, y, and the wheel's steps + 1000 *
// modifiers; or 2, x, y, and the steps sideways of the wheel event that follows it.
export function createCanvas() {
  const canvas = document.createElement('canvas');
  const queue = [];
  canvas.swarfEvents = queue;
  canvas.className = 'swarf-viewer';
  Object.assign(canvas.style, { width: '100%', height: '100%', display: 'block', touchAction: 'none', outline: 'none' });
  const dpr = () => window.devicePixelRatio || 1;
  // The events stop here: Avalonia, whose elements hold the canvas, would otherwise take the pointer capture as they
  // bubble up, and the button's release would never reach the canvas.
  const send = (kind, e) => {
    e.stopPropagation();
    const code = kind | (button(e) << 4) | (modifiers(e) << 8);
    // Moves between frames are only the last one's worth drawing: replace a queued move with the newer one.
    const last = queue.length - 4;
    if (kind === 1 && last >= 0 && queue[last] === 0 && (queue[last + 1] & 0xF) === 1) queue.length = last;
    queue.push(0, code, e.offsetX * dpr(), e.offsetY * dpr());
  };
  canvas.addEventListener('pointerdown', e => { if (history(e)) e.preventDefault(); canvas.setPointerCapture(e.pointerId); send(0, e); });
  // A second button pressed or let go while another is held comes as a move with that button named (the Pointer Events
  // chord rule): sent as its press or release, for a chord (FreeCAD's middle with left), then as the move.
  canvas.addEventListener('pointermove', e => {
    // e.buttons has a bit for each button held: left 1, right 2, middle 4, back 8, forward 16.
    if (e.button >= 0) send(e.buttons & ([1, 4, 2, 8, 16][e.button] ?? 0) ? 0 : 2, e);
    send(1, e);
  });
  canvas.addEventListener('pointerup', e => { if (history(e)) e.preventDefault(); send(2, e); canvas.releasePointerCapture(e.pointerId); });
  for (const name of ['mousedown', 'mouseup', 'auxclick']) {
    canvas.addEventListener(name, e => { if (history(e)) { e.preventDefault(); e.stopPropagation(); } });
  }
  canvas.addEventListener('pointerleave', e => send(3, e));
  // Capture lost to something else (the page losing the focus, the system): the drag under way ends (BrowserPointer).
  canvas.addEventListener('lostpointercapture', e => send(4, e));
  canvas.addEventListener('wheel', e => {
    e.preventDefault();
    e.stopPropagation();
    // One step a notch (about 100 pixels of scrolling, or 3 lines); positive is away from the user: zoom in. The keys
    // held ride along in thousands (a callback takes three numbers): steps + 1000 * modifiers, the steps kept small.
    const pixels = e.deltaMode === 1 ? e.deltaY * 33 : e.deltaMode === 2 ? e.deltaY * 100 : e.deltaY;
    const steps = Math.max(-50, Math.min(50, -pixels / 100));
    // Sideways (a touchpad's two fingers), as its own event just before, for a scroll that pans (NavigationSettings).
    const sideways = e.deltaMode === 1 ? e.deltaX * 33 : e.deltaMode === 2 ? e.deltaX * 100 : e.deltaX;
    if (sideways !== 0) queue.push(2, e.offsetX * dpr(), e.offsetY * dpr(), Math.max(-50, Math.min(50, -sideways / 100)));
    queue.push(1, e.offsetX * dpr(), e.offsetY * dpr(), steps + 1000 * modifiers(e));
  }, { passive: false });
  canvas.addEventListener('contextmenu', e => e.preventDefault());
  return canvas;
}

// Makes the canvas's WebGL2 context (24-bit depth, a stencil, multisampled) and returns a description of it. The
// drawing buffer is preserved: a frame that makes a new mesh or label texture is replayed in two parts (BrowserGl
// flushes before the call that returns its handle), and in the multithreaded build the browser may show the canvas
// between them. Unpreserved, the buffer would be cleared to black when shown, and the second part drawn on that (a
// black view with only the highlights, seen in testing); preserved, it's drawn over the first part.
export function init(canvas) {
  const context = canvas.getContext('webgl2', { alpha: false, depth: true, stencil: true, antialias: true,
                                                preserveDrawingBuffer: true, powerPreference: 'high-performance' });
  if (!context) throw new Error('This browser has no WebGL2 (canvas.getContext("webgl2") returned null).');
  canvas.swarfGl = context;
  gl = context;
  const info = gl.getExtension('WEBGL_debug_renderer_info');
  const renderer = info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
  return `${renderer}; depth ${gl.getParameter(gl.DEPTH_BITS)}, stencil ${gl.getParameter(gl.STENCIL_BITS)}, ` +
         `samples ${gl.getParameter(gl.SAMPLES)}`;
}

export function makeCurrent(canvas) { gl = canvas.swarfGl; }

// Matches the drawing buffer to the canvas's size on screen in device pixels; returns width * 65536 + height.
export function resize(canvas) {
  const dpr = window.devicePixelRatio || 1;
  const w = Math.max(1, Math.min(32767, Math.round(canvas.clientWidth * dpr)));
  const h = Math.max(1, Math.min(32767, Math.round(canvas.clientHeight * dpr)));
  if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  return w * 65536 + h;
}

export const devicePixelRatio = () => window.devicePixelRatio || 1;

// Resolves on the next animation frame: 1 with the canvas in the page, 0 before it has been put there, −1 once it has
// left it (C# stops asking then).
export function nextFrame(canvas) {
  return new Promise(resolve => requestAnimationFrame(() => {
    if (canvas.isConnected) canvas.swarfSeen = true;
    resolve(canvas.isConnected ? 1 : canvas.swarfSeen ? -1 : 0);
  }));
}

// The events queued since the last call, four numbers each (see createCanvas), and an empty queue.
export function takeEvents(canvas) {
  const queue = canvas.swarfEvents;
  const events = queue.slice();
  queue.length = 0;
  return events;
}

export function program(vs, fs) {
  const shader = (type, source, what) => {
    const s = gl.createShader(type);
    gl.shaderSource(s, source);
    gl.compileShader(s);
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(`${what} doesn't compile: ${gl.getShaderInfoLog(s)}`);
    return s;
  };
  const p = gl.createProgram();
  const v = shader(gl.VERTEX_SHADER, vs, 'a vertex shader');
  const f = shader(gl.FRAGMENT_SHADER, fs, 'a fragment shader');
  gl.attachShader(p, v);
  gl.attachShader(p, f);
  gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(`a program doesn't link: ${gl.getProgramInfoLog(p)}`);
  gl.deleteShader(v);
  gl.deleteShader(f);
  return keep(p);
}

export const uniformLocation = (p, name) => keep(gl.getUniformLocation(objects[p], name));

function upload(target, view) {
  const b = gl.createBuffer();
  gl.bindBuffer(target, b);
  // slice() copies out of the WebAssembly heap: the view is valid only during this call.
  gl.bufferData(target, view.slice(), gl.STATIC_DRAW);
  return b;
}

export function vertexArray(view, indexView, sizes) {
  const vao = gl.createVertexArray();
  gl.bindVertexArray(vao);
  const buffers = [upload(gl.ARRAY_BUFFER, view)];
  if (indexView.byteLength > 0) buffers.push(upload(gl.ELEMENT_ARRAY_BUFFER, indexView));
  const stride = sizes.reduce((s, n) => s + n, 0) * 4;
  let offset = 0;
  sizes.forEach((n, i) => {
    gl.enableVertexAttribArray(i);
    gl.vertexAttribPointer(i, n, gl.FLOAT, false, stride, offset);
    offset += n * 4;
  });
  gl.bindVertexArray(null);
  return keep({ vao, buffers });
}

export function deleteVertexArray(handle) {
  const o = objects[handle];
  if (!o) return;
  gl.deleteVertexArray(o.vao);
  o.buffers.forEach(b => gl.deleteBuffer(b));
  objects[handle] = null;
}

export function texture(view, width, height) {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, view.slice());
  gl.generateMipmap(gl.TEXTURE_2D);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  return keep(t);
}

export function deleteTexture(handle) {
  if (!objects[handle]) return;
  gl.deleteTexture(objects[handle]);
  objects[handle] = null;
}

export function bindTexture(t) { gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, objects[t]); }
export const useProgram = p => gl.useProgram(objects[p]);
export const bindVertexArray = v => gl.bindVertexArray(v ? objects[v].vao : null);
export const viewport = (x, y, w, h) => gl.viewport(x, y, w, h);
export const clearColor = (r, g, b, a) => gl.clearColor(r, g, b, a);
export const clear = bits => gl.clear(bits);
export const enable = cap => gl.enable(cap);
export const disable = cap => gl.disable(cap);
export const depthFunc = f => gl.depthFunc(f);
export const depthMask = write => gl.depthMask(write);
export const colorMask = (r, g, b, a) => gl.colorMask(r, g, b, a);
export const cullFace = face => gl.cullFace(face);
export const blendFunc = (s, d) => gl.blendFunc(s, d);
export const stencilFunc = (f, ref, mask) => gl.stencilFunc(f, ref, mask);
export const stencilOp = (fail, zfail, pass) => gl.stencilOp(fail, zfail, pass);
export const polygonOffset = (f, u) => gl.polygonOffset(f, u);
export const uniform1f = (l, x) => gl.uniform1f(objects[l], x);
export const uniform2f = (l, x, y) => gl.uniform2f(objects[l], x, y);
export const uniform3f = (l, x, y, z) => gl.uniform3f(objects[l], x, y, z);
export const uniform4f = (l, x, y, z, w) => gl.uniform4f(objects[l], x, y, z, w);
const matrix = new Float32Array(16);
export function uniformMatrix4fv(l, view) {
  matrix.set(new Float32Array(view.slice().buffer));
  gl.uniformMatrix4fv(objects[l], false, matrix);
}
export const drawElements = (mode, count, first) => gl.drawElements(mode, count, gl.UNSIGNED_INT, first * 4);
export const drawArrays = (mode, first, count) => gl.drawArrays(mode, first, count);
export const getError = () => gl.getError();

// A frame's calls, recorded by C# (BrowserGl) as numbers: an operation's number, then its arguments. Replayed here in
// one call, so the browser never shows the canvas half drawn (in the multithreaded build each call from C# is a task of
// its own on this thread). The numbers match BrowserGl's Op.
export function replay(canvas, view) {
  gl = canvas.swarfGl;
  const c = new Float64Array(view.slice().buffer);
  for (let i = 0; i < c.length;) {
    switch (c[i++]) {
      case 1: bindTexture(c[i++]); break;
      case 2: useProgram(c[i++]); break;
      case 3: bindVertexArray(c[i++]); break;
      case 4: gl.viewport(c[i], c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
      case 5: gl.clearColor(c[i], c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
      case 6: gl.clear(c[i++]); break;
      case 7: gl.enable(c[i++]); break;
      case 8: gl.disable(c[i++]); break;
      case 9: gl.depthFunc(c[i++]); break;
      case 10: gl.depthMask(c[i++] !== 0); break;
      case 11: gl.colorMask(c[i] !== 0, c[i + 1] !== 0, c[i + 2] !== 0, c[i + 3] !== 0); i += 4; break;
      case 12: gl.cullFace(c[i++]); break;
      case 13: gl.blendFunc(c[i], c[i + 1]); i += 2; break;
      case 14: gl.stencilFunc(c[i], c[i + 1], c[i + 2]); i += 3; break;
      case 15: gl.stencilOp(c[i], c[i + 1], c[i + 2]); i += 3; break;
      case 16: gl.polygonOffset(c[i], c[i + 1]); i += 2; break;
      case 17: gl.uniform1f(objects[c[i]], c[i + 1]); i += 2; break;
      case 18: gl.uniform2f(objects[c[i]], c[i + 1], c[i + 2]); i += 3; break;
      case 19: gl.uniform3f(objects[c[i]], c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
      case 20: gl.uniform4f(objects[c[i]], c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
      case 21: matrix.set(c.subarray(i + 1, i + 17)); gl.uniformMatrix4fv(objects[c[i]], false, matrix); i += 17; break;
      case 22: gl.drawElements(c[i], c[i + 1], gl.UNSIGNED_INT, c[i + 2] * 4); i += 3; break;
      case 23: gl.drawArrays(c[i], c[i + 1], c[i + 2]); i += 3; break;
      case 24: deleteVertexArray(c[i++]); break;
      case 25: deleteTexture(c[i++]); break;
      default: throw new Error(`replay: no operation ${c[i - 1]} at ${i - 1} (webgl.js and BrowserGl.cs disagree)`);
    }
  }
}
