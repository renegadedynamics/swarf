// The viewer's WebGL2 layer (C19, A2): C# drives the drawing and each function here is one WebGL call, or a few that
// always go together. WebGL objects go back to C# as small integer handles. Each viewer has a canvas of its own, which
// Avalonia hosts; the canvas covers Avalonia's surface there (airspace), so Avalonia never sees its pointer events, and
// they are forwarded to C# here. C# imports this module as "SwarfGl" (BrowserViewer.LoadAsync).

let gl = null;           // the context being drawn into: the current canvas's
const objects = [null];  // handle → WebGL object; 0 is none
const keep = o => { objects.push(o); return objects.length - 1; };

// Pointer events, packed for C#: kind (0 down, 1 move, 2 up, 3 leave) | button << 4 | modifiers << 8, with x and y in
// device pixels.
const modifiers = e => (e.shiftKey ? 1 : 0) | (e.ctrlKey || e.metaKey ? 2 : 0) | (e.altKey ? 4 : 0);
const button = e => e.button === 0 ? 0 : e.button === 1 ? 1 : 2;

export function createCanvas(onPointer, onWheel) {
  const canvas = document.createElement('canvas');
  canvas.className = 'swarf-viewer';
  Object.assign(canvas.style, { width: '100%', height: '100%', display: 'block', touchAction: 'none', outline: 'none' });
  const dpr = () => window.devicePixelRatio || 1;
  // The events stop here: Avalonia, whose elements hold the canvas, would otherwise take the pointer capture as they
  // bubble up, and the button's release would never reach the canvas.
  const send = (kind, e) => {
    e.stopPropagation();
    onPointer(kind | (button(e) << 4) | (modifiers(e) << 8), e.offsetX * dpr(), e.offsetY * dpr());
  };
  canvas.addEventListener('pointerdown', e => { canvas.setPointerCapture(e.pointerId); send(0, e); });
  canvas.addEventListener('pointermove', e => send(1, e));
  canvas.addEventListener('pointerup', e => { send(2, e); canvas.releasePointerCapture(e.pointerId); });
  canvas.addEventListener('pointerleave', e => send(3, e));
  canvas.addEventListener('wheel', e => {
    e.preventDefault();
    e.stopPropagation();
    // One step a notch (about 100 pixels of scrolling, or 3 lines); positive is away from the user: zoom in. The keys
    // held ride along in thousands (a callback takes three numbers): steps + 1000 * modifiers, the steps kept small.
    const pixels = e.deltaMode === 1 ? e.deltaY * 33 : e.deltaMode === 2 ? e.deltaY * 100 : e.deltaY;
    const steps = Math.max(-50, Math.min(50, -pixels / 100));
    onWheel(e.offsetX * dpr(), e.offsetY * dpr(), steps + 1000 * modifiers(e));
  }, { passive: false });
  canvas.addEventListener('contextmenu', e => e.preventDefault());
  return canvas;
}

// Makes the canvas's WebGL2 context (24-bit depth, a stencil, multisampled) and returns a description of it.
export function init(canvas) {
  const context = canvas.getContext('webgl2', { alpha: false, depth: true, stencil: true, antialias: true,
                                                preserveDrawingBuffer: false, powerPreference: 'high-performance' });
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

// Calls onFrame on every animation frame until the canvas leaves the page; C# draws only when something changed.
export function startLoop(canvas, onFrame) {
  let seen = false;
  const step = () => {
    if (canvas.isConnected) seen = true;
    else if (seen) return;
    if (seen) onFrame();
    requestAnimationFrame(step);
  };
  requestAnimationFrame(step);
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
