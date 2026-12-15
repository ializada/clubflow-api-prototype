export class ApiError extends Error {
  constructor(status, error) {
    super(error?.message ?? 'The server could not complete this request.');
    this.status = status;
    this.code = error?.code;
    this.fields = Object.fromEntries((error?.details ?? []).map(({ field, message }) => [field, message]));
  }
}

async function send(path, options) {
  let response;
  try {
    response = await fetch(`/api/v1${path}`, { credentials: 'same-origin', ...options });
  } catch (error) {
    if (error.name === 'AbortError') throw error;
    throw new Error('ClubFlow could not reach the server. Check your connection and try again.');
  }
  const payload = await response.json().catch(() => null);
  if (!response.ok || !payload?.success) {
    if (response.status === 401 && !path.startsWith('/auth/')) {
      window.dispatchEvent(new Event('clubflow:session-expired'));
    }
    throw new ApiError(response.status, payload?.error);
  }
  return payload;
}

export async function api(path, { method = 'GET', body, signal } = {}) {
  const options = { method, signal, headers: {} };
  if (method !== 'GET') {
    const { data } = await send('/auth/csrf', { signal });
    options.headers['X-CSRF-TOKEN'] = data.requestToken;
  }
  if (body !== undefined) {
    options.headers['Content-Type'] = 'application/json';
    options.body = JSON.stringify(body);
  }
  return send(path, options);
}

export async function registrationForEvent(eventId, signal) {
  for (let page = 1; ; page++) {
    const { data, meta } = await api(`/registrations/me?page=${page}&perPage=100`, { signal });
    const registration = data.find((item) => item.event.id === eventId);
    if (registration || page * meta.perPage >= meta.total) return registration;
  }
}
