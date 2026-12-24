// Cloudflare Pages Function: Same-origin reverse proxy for /api/* -> Render backend origin.
//
// Required Cloudflare Pages Environment Variables (Production & Preview):
//   BACKEND_ORIGIN         Fixed HTTPS Render service URL (e.g., https://override-api.onrender.com)
//   OVERRIDE_PROXY_SECRET  Shared secret matching Render's Proxy__SharedSecret (encrypted secret!)
//
// Security guarantees:
// - Uses a fixed server-side upstream origin (never accepts user-supplied target URLs).
// - Injects X-Override-Proxy-Secret so the Render origin can reject direct bypass requests.
// - Never exposes OVERRIDE_PROXY_SECRET to frontend bundles.
// - Disables caching of all API responses (Cache-Control: no-store).
// - Preserves cookies, Set-Cookie headers, request bodies, status codes, and response headers.

interface Env {
  BACKEND_ORIGIN?: string;
  OVERRIDE_PROXY_SECRET?: string;
}

interface PagesContext {
  request: Request;
  env: Env;
}

const HOP_BY_HOP_HEADERS = new Set([
  'connection',
  'keep-alive',
  'proxy-authenticate',
  'proxy-authorization',
  'te',
  'trailer',
  'transfer-encoding',
  'upgrade',
  'host',
]);

export const onRequest = async (context: PagesContext): Promise<Response> => {
  const { request, env } = context;

  const rawOrigin = (env.BACKEND_ORIGIN ?? '').trim().replace(/\/+$/, '');
  if (!rawOrigin || !rawOrigin.startsWith('https://')) {
    return new Response(
      JSON.stringify({
        title: 'API proxy is not configured.',
        detail: 'Missing or invalid BACKEND_ORIGIN HTTPS URL in Cloudflare Pages environment.',
      }),
      {
        status: 502,
        headers: {
          'Content-Type': 'application/json',
          'Cache-Control': 'no-store, no-cache, must-revalidate, private',
        },
      },
    );
  }

  // Strictly construct upstream URL from the fixed configured origin + incoming path & query only.
  const incomingUrl = new URL(request.url);
  if (!incomingUrl.pathname.startsWith('/api/')) {
    return new Response(JSON.stringify({ title: 'Invalid proxy path.' }), {
      status: 400,
      headers: {
        'Content-Type': 'application/json',
        'Cache-Control': 'no-store',
      },
    });
  }

  const upstreamBase = new URL(rawOrigin);
  const targetUrl = new URL(`${incomingUrl.pathname}${incomingUrl.search}`, upstreamBase);

  // Copy request headers while stripping hop-by-hop headers.
  const forwardHeaders = new Headers();
  request.headers.forEach((value, key) => {
    if (!HOP_BY_HOP_HEADERS.has(key.toLowerCase())) {
      forwardHeaders.set(key, value);
    }
  });

  // Pass client IP and origin metadata for rate limiting & CSRF Origin checks on the backend.
  const cfConnectingIp = request.headers.get('CF-Connecting-IP');
  if (cfConnectingIp) {
    forwardHeaders.set('CF-Connecting-IP', cfConnectingIp);
  }
  forwardHeaders.set('X-Forwarded-Proto', incomingUrl.protocol.replace(':', ''));
  forwardHeaders.set('X-Forwarded-Host', incomingUrl.host);

  // Inject shared secret protecting the Render origin from direct bypasses.
  if (env.OVERRIDE_PROXY_SECRET && env.OVERRIDE_PROXY_SECRET.trim().length > 0) {
    forwardHeaders.set('X-Override-Proxy-Secret', env.OVERRIDE_PROXY_SECRET.trim());
  }

  const method = request.method.toUpperCase();
  const hasBody = method !== 'GET' && method !== 'HEAD';

  let upstreamResponse: Response;
  try {
    upstreamResponse = await fetch(targetUrl.toString(), {
      method,
      headers: forwardHeaders,
      body: hasBody ? request.body : undefined,
      redirect: 'manual',
    });
  } catch {
    return new Response(
      JSON.stringify({
        title: 'Backend API unavailable.',
        detail: 'The upstream API server could not be reached. If using Render free tier, it may be waking up from sleep.',
      }),
      {
        status: 502,
        headers: {
          'Content-Type': 'application/json',
          'Cache-Control': 'no-store, no-cache, must-revalidate, private',
        },
      },
    );
  }

  // Copy response headers, explicitly preserving multiple Set-Cookie headers.
  const responseHeaders = new Headers();
  upstreamResponse.headers.forEach((value, key) => {
    const lower = key.toLowerCase();
    if (!HOP_BY_HOP_HEADERS.has(lower) && lower !== 'set-cookie') {
      responseHeaders.set(key, value);
    }
  });

  const getSetCookie = (upstreamResponse.headers as unknown as { getSetCookie?: () => string[] }).getSetCookie;
  if (typeof getSetCookie === 'function') {
    for (const cookie of getSetCookie.call(upstreamResponse.headers)) {
      responseHeaders.append('Set-Cookie', cookie);
    }
  } else {
    const singleCookie = upstreamResponse.headers.get('set-cookie');
    if (singleCookie) {
      responseHeaders.append('Set-Cookie', singleCookie);
    }
  }

  // Strictly disable caching of all authenticated/dynamic API responses.
  responseHeaders.set('Cache-Control', 'no-store, no-cache, must-revalidate, private');
  responseHeaders.set('Pragma', 'no-cache');

  return new Response(upstreamResponse.body, {
    status: upstreamResponse.status,
    statusText: upstreamResponse.statusText,
    headers: responseHeaders,
  });
};
