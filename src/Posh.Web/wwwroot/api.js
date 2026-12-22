// Client for the training API (Posh.Web/PoshApi.cs). The session is a cookie, sent same-origin.
const Api = (() => {
  class AuthError extends Error { }

  async function call(method, url, body) {
    let r;
    try {
      r = await fetch(url, {
        method, credentials: 'same-origin',
        headers: { Accept: 'application/json', ...(body && { 'Content-Type': 'application/json' }) },
        body: body && JSON.stringify(body),
      });
    } catch { throw new Error('offline'); }
    if (r.status === 401) throw new AuthError('session');
    if (!r.ok) {
      let code;
      try { code = (await r.json()).code; } catch { }
      throw new Error(code || 'server'); // the code is a key in i18n.js
    }
    const text = await r.text();
    return text ? JSON.parse(text) : null;
  }

  return {
    AuthError,
    sendCode: phone => call('POST', '/api/otp', { phone }),
    signIn: (phone, code) => call('POST', '/api/session', { phone, code }),
    signOut: () => call('DELETE', '/api/session'),
    csvUrl: '/api/admin/people.csv',
    me: () => call('GET', '/api/me'),
    saveProfile: (name, language) => call('PUT', '/api/me', { name, language }),
    progress: slidesDone => call('PUT', '/api/me/progress', { slidesDone }),
    slides: lang => call('GET', `/api/training/${lang}`),
    quiz: lang => call('GET', `/api/quiz/${lang}`),
    submit: (language, answers) => call('POST', '/api/attempts', { language, answers }),
    people: () => call('GET', '/api/admin/people'),
  };
})();
