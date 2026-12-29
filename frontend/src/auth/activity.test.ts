import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { HEARTBEAT_MS, trackActivity } from './activity';

describe('trackActivity', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  const type = () => window.dispatchEvent(new KeyboardEvent('keydown'));

  it('sends nothing while the user is idle, so the server can time the session out', () => {
    const ping = vi.fn();
    const stop = trackActivity(ping);
    vi.advanceTimersByTime(HEARTBEAT_MS * 60);
    expect(ping).not.toHaveBeenCalled();
    stop();
  });

  it('reports continuous activity once per interval', () => {
    const ping = vi.fn();
    const stop = trackActivity(ping);
    for (let i = 0; i < 180; i++) {
      type();
      vi.advanceTimersByTime(1000);
    }
    expect(ping).toHaveBeenCalledTimes(3);
    stop();
  });

  it('still reports activity that happened just after a ping, and scrolling inside a container', () => {
    const ping = vi.fn();
    const stop = trackActivity(ping);
    const box = document.body.appendChild(document.createElement('div'));
    vi.advanceTimersByTime(HEARTBEAT_MS * 5);
    type();
    vi.advanceTimersByTime(1);
    expect(ping).toHaveBeenCalledTimes(1);
    box.dispatchEvent(new Event('scroll'));
    vi.advanceTimersByTime(HEARTBEAT_MS);
    expect(ping).toHaveBeenCalledTimes(2);
    box.remove();
    stop();
  });

  it('stops after cleanup', () => {
    const ping = vi.fn();
    trackActivity(ping)();
    type();
    vi.advanceTimersByTime(HEARTBEAT_MS * 2);
    expect(ping).not.toHaveBeenCalled();
  });
});
