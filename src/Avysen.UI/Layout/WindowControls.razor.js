// Tells the window controls how the desktop app's window is. The shell's preload (window.avysen) has the members;
// a plain browser, or an older shell, doesn't, and then this does nothing. It holds no logic of its own.

const members = ["minimizeWindow", "toggleMaximizeWindow", "closeWindow", "getWindowState", "onWindowState"];

let stopListening = null;
let reconnected = null;

// Starts telling `component` the window's state. Resolves to that state, or to null when there is no window to control.
export async function start(component) {
  stop();

  const api = window.avysen;
  if (!api || !members.every((member) => typeof api[member] === "function")) {
    return null;
  }

  const push = (state) => component.invokeMethodAsync("OnWindowState", state.maximized === true, state.focused === true);

  stopListening = api.onWindowState((state) => void push(state).catch(() => {}));

  // The page can have missed events while it was cut off from the host: read the state again when it is back.
  const modal = document.getElementById("components-reconnect-modal");
  if (modal) {
    reconnected = async (event) => {
      if (event.detail?.state === "hide") {
        await push(await api.getWindowState()).catch(() => {});
      }
    };
    modal.addEventListener("components-reconnect-state-changed", reconnected);
  }

  const state = await api.getWindowState();
  return { maximized: state.maximized === true, focused: state.focused === true };
}

export function stop() {
  stopListening?.();
  stopListening = null;
  if (reconnected) {
    document.getElementById("components-reconnect-modal")?.removeEventListener("components-reconnect-state-changed", reconnected);
    reconnected = null;
  }
}
