import '@testing-library/jest-dom'

// Node.js v25 ships a native localStorage (requires --localstorage-file flag) that
// shadows jsdom's implementation. Explicitly install jsdom's Storage on globalThis so
// tests can call localStorage.clear() / setItem() / getItem() without the flag.
const jsdomWindow = (globalThis as unknown as { jsdom?: { window: Window } }).jsdom?.window
if (jsdomWindow) {
  Object.defineProperty(globalThis, 'localStorage', {
    value: jsdomWindow.localStorage,
    writable: true,
    configurable: true,
  })
  Object.defineProperty(globalThis, 'sessionStorage', {
    value: jsdomWindow.sessionStorage,
    writable: true,
    configurable: true,
  })
}
