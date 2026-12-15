import { describe, expect, it, vi } from 'vitest';
import { createWebViewTransport, RpcError, type WebView2HostLike } from '@/api/transport';

class FakeWebView2Host implements WebView2HostLike {
  readonly posted: unknown[] = [];
  private readonly listeners = new Set<(event: MessageEvent<unknown>) => void>();

  postMessage(message: unknown): void {
    this.posted.push(message);
  }

  addEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void {
    if (type === 'message') {
      this.listeners.add(listener);
    }
  }

  removeEventListener(type: 'message', listener: (event: MessageEvent<unknown>) => void): void {
    if (type === 'message') {
      this.listeners.delete(listener);
    }
  }

  emitFromHost(data: unknown): void {
    const event = { data } as MessageEvent<unknown>;
    for (const listener of this.listeners) {
      listener(event);
    }
  }
}

describe('JSON-RPC 2.0 WebView2 Transport', () => {
  it('resolves invoke responses by matching id (handles object and JSON string payloads)', async () => {
    const fakeHost = new FakeWebView2Host();
    const transport = createWebViewTransport(fakeHost, 1000);
    expect(transport.isNativeHost).toBe(true);

    const p1 = transport.invoke<{ ok: boolean }>('app.getBootstrap');
    const p2 = transport.invoke<{ count: number }>('app.windowControl', { action: 'getState' });

    expect(fakeHost.posted).toHaveLength(2);
    const req1 = fakeHost.posted[0] as { id: number; method: string };
    const req2 = fakeHost.posted[1] as { id: number; method: string };

    // Out-of-order response + string JSON payload resilience
    fakeHost.emitFromHost(JSON.stringify({ id: req2.id, result: { count: 42 } }));
    fakeHost.emitFromHost({ id: req1.id, result: { ok: true } });

    await expect(p1).resolves.toEqual({ ok: true });
    await expect(p2).resolves.toEqual({ count: 42 });
  });

  it('rejects with RpcError when host returns error payload', async () => {
    const fakeHost = new FakeWebView2Host();
    const transport = createWebViewTransport(fakeHost, 1000);

    const promise = transport.invoke('unknown.method');
    const req = fakeHost.posted[0] as { id: number };
    fakeHost.emitFromHost({
      id: req.id,
      error: { code: 'METHOD_NOT_FOUND', message: 'Method not found' },
    });

    await expect(promise).rejects.toBeInstanceOf(RpcError);
    await expect(promise).rejects.toMatchObject({
      code: 'METHOD_NOT_FOUND',
      message: 'Method not found',
    });
  });

  it('dispatches host push events and cleans up on unsubscribe', () => {
    const fakeHost = new FakeWebView2Host();
    const transport = createWebViewTransport(fakeHost, 1000);
    const handler = vi.fn();

    const off = transport.on<{ isMaximized: boolean }>('window.stateChanged', handler);
    fakeHost.emitFromHost({ event: 'window.stateChanged', data: { isMaximized: true } });
    expect(handler).toHaveBeenCalledTimes(1);
    expect(handler).toHaveBeenCalledWith({ isMaximized: true });

    off();
    fakeHost.emitFromHost({ event: 'window.stateChanged', data: { isMaximized: false } });
    expect(handler).toHaveBeenCalledTimes(1);
  });

  it('falls back to browser mock when native host is absent', async () => {
    const transport = createWebViewTransport(undefined, 1000);
    expect(transport.isNativeHost).toBe(false);

    const bootstrap = await transport.invoke<{ isWebViewHost: boolean; virtualHosts: { app: string } }>(
      'app.getBootstrap',
    );
    expect(bootstrap.isWebViewHost).toBe(false);
    expect(bootstrap.virtualHosts.app).toBe('https://app.d4c.local');
  });
});
