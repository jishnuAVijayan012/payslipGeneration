export const HEARTBEAT_MS = 60_000;
const EVENTS = ['pointerdown', 'pointermove', 'keydown', 'wheel', 'scroll', 'touchstart'] as const;

/**
 * The server signs a user out after a time without requests, so typing, scrolling or reading must reach it too.
 * Calls ping after user activity, at most once per HEARTBEAT_MS, and always once after the latest activity
 * (so the idle time never starts before the user actually stopped). Returns the cleanup.
 */
export function trackActivity(ping: () => void): () => void {
  let sentAt = Date.now();
  let timer: ReturnType<typeof setTimeout> | undefined;
  const send = () => {
    timer = undefined;
    sentAt = Date.now();
    ping();
  };
  const onActivity = () => {
    if (timer === undefined) timer = setTimeout(send, Math.max(0, sentAt + HEARTBEAT_MS - Date.now()));
  };
  // capture: scroll events of inner containers (the salary grid) do not bubble to the window
  const options = { capture: true, passive: true };
  EVENTS.forEach((e) => window.addEventListener(e, onActivity, options));
  return () => {
    EVENTS.forEach((e) => window.removeEventListener(e, onActivity, options));
    clearTimeout(timer);
  };
}
