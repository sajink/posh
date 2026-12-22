(() => {
  const $ = s => document.querySelector(s);
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const main = $('#main');

  const saved = localStorage.getItem('posh.lang');
  let lang = LANGS[saved] ? saved : 'en';
  let me = null;
  let slides = [];                                  // in the current language
  let quiz = [];
  let answers = [];
  let result = null;
  let view = 'gate';
  const gate = { phone: '', sent: false, code: '', resendAt: 0, tick: 0 }; // sign-in: the number, then its code
  const at = { slide: 0, line: 0, playing: false };  // the player: slide, subtitle line
  let timer;

  const t = (key, vars = {}) => TEXT[lang][key].replace(/\{(\w+)\}/g, (_, k) => vars[k]);
  const date = iso => new Intl.DateTimeFormat(`${lang}-IN-u-nu-latn`, { dateStyle: 'medium', timeZone: 'Asia/Kolkata' }).format(new Date(iso));

  function toast(msg) {
    const el = $('#toast');
    el.textContent = msg;
    el.classList.add('show');
    clearTimeout(toast.h);
    toast.h = setTimeout(() => el.classList.remove('show'), 4000);
  }

  /** Runs an action; a lapsed session goes back to sign-in, anything else shows what to do. True when it worked. */
  async function run(fn) {
    try { await fn(); return true; }
    catch (e) {
      if (e instanceof Api.AuthError) { me = null; gate.sent = false; show('gate'); }
      toast(t(TEXT.en[e.message] ? e.message : 'server'));
      return false;
    }
  }

  function chrome() {
    document.documentElement.lang = lang;
    document.title = t('brand');
    document.querySelectorAll('[data-t]').forEach(el => { el.textContent = t(el.dataset.t); });
    $('#lang').value = lang;
    $('#sign-out').hidden = !me;
    $('#records').hidden = !me?.isAdmin;
  }

  function show(v, { focus = true } = {}) {
    if (v !== 'slides') stop();
    view = v;
    chrome();
    views[v]();
    if (focus) { scrollTo(0, 0); main.focus({ preventScroll: true }); }
  }

  const langPicker = () => `<fieldset class="pick"><legend>${t('pickLang')}</legend><div>${Object.entries(LANGS).map(([id, name]) =>
    `<label><input type="radio" name="lang" value="${id}" ${id === lang ? 'checked' : ''}><span lang="${id}">${name}</span></label>`).join('')}</div></fieldset>`;
  /** Posh:CommitteeContact is "email;name,phone;name,phone": one line each, with emails and phone numbers as links. */
  const contactPart = p => {
    const digits = p.replace(/[\s()-]/g, '');
    if (/^[^\s@]+@[^\s@]+$/.test(p)) return `<a href="mailto:${esc(p)}">${esc(p)}</a>`;
    if (/^\+?\d{3,15}$/.test(digits)) return `<a href="tel:${/^[6-9]\d{9}$/.test(digits) ? '+91' : ''}${digits}">${esc(p)}</a>`;
    return `<span>${esc(p)}</span>`;
  };
  const contact = () => {
    const lines = (me?.committeeContact ?? '').split(';').map(r => r.split(',').map(p => p.trim()).filter(Boolean)).filter(r => r.length);
    return lines.length ? `<div class="contact"><b>${t('contact')}</b><ul>${lines.map(r => `<li>${r.map(contactPart).join(' ')}</li>`).join('')}</ul></div>` : '';
  };
  const resultTag = p => `<span class="tag ${p ? 'good' : 'bad'}">${t(p ? 'passed' : 'notPassed')}</span>`;
  const trained = () => me.slidesDone >= me.slideCount;

  const views = {
    gate() {
      main.innerHTML = `<div class="gate ${gate.sent ? 'sent' : ''}"><div>
          <h1>${t('gateTitle')}</h1><p class="intro">${t('gateText')}</p>${langPicker()}
          <form id="otp" class="otp" novalidate>${gate.sent
            ? `<p>${t('codeSent', { phone: `<bdi>+91 ${esc(gate.phone)}</bdi>` })}</p>
               <label class="field"><span>${t('codeLabel')}</span><input type="text" name="code" class="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" value="${esc(gate.code)}" aria-describedby="otp-err"></label>`
            : `<label class="field"><span>${t('mobileLabel')}</span><input type="text" name="phone" inputmode="tel" autocomplete="tel-national" maxlength="16" value="${esc(gate.phone)}" aria-describedby="otp-err gate-note"></label>`}
            <p class="err" id="otp-err" role="alert" hidden></p>
            <div class="actions"><button class="btn btn-primary" name="go" value="ok">${t(gate.sent ? 'verify' : 'sendCode')}</button>
              ${gate.sent ? `<button class="btn-text" type="button" id="resend"></button><button class="btn-text" type="button" id="change-number">${t('changeNumber')}</button>` : ''}</div>
            ${gate.sent ? '' : `<p class="muted" id="gate-note">${t('gateNote')}</p>`}
          </form>
        </div><div class="gate-art">${Art(0)}</div></div>`;
      paintResend();
    },

    home() {
      const pass = me.attempts.find(a => a.passed);
      const started = me.slidesDone > 0;
      main.innerHTML = `<form class="home" id="home" novalidate>
        <h1>${me.name ? t('hello', { name: esc(me.name) }) : t('brand')}</h1>
        ${pass ? `<p class="note-good">${t('passedOn', { date: date(pass.takenAt), score: pass.score, total: pass.total })}</p>` : ''}
        ${me.attempts.length ? '' : `<label class="field"><span>${t('yourName')}</span>
          <input type="text" name="name" maxlength="80" autocomplete="name" value="${esc(me.name)}" aria-describedby="name-help name-err">
          <small id="name-help">${t('nameHelp')}</small><span class="err" id="name-err" hidden>${t('nameErr')}</span></label>`}
        ${langPicker()}
        <ul class="steps">
          <li>${t('stepSlides', { done: me.slidesDone, total: me.slideCount })}<div class="meter"><i style="width:${me.slidesDone / me.slideCount * 100}%"></i></div></li>
          <li>${t('stepQuiz')}${trained() ? '' : `<br><span class="muted">${t('quizLocked')}</span>`}</li>
        </ul>
        <div class="actions">${trained()
          ? `<button class="btn ${pass ? '' : 'btn-primary'}" name="go" value="quiz">${t(me.attempts.length ? 'retake' : 'takeQuiz')}</button><button class="btn" name="go" value="again">${t('again')}</button>`
          : `<button class="btn btn-primary" name="go" value="slides">${t(started ? 'resume' : 'start')}</button>`}</div>
        ${contact()}
        ${me.attempts.length ? `<div><h2>${t('yourAttempts')}</h2><div class="table-wrap"><table><thead><tr><th>${t('date')}</th><th>${t('score')}</th><th>${t('result')}</th></tr></thead><tbody>${
          [...me.attempts].reverse().map(a => `<tr><td>${date(a.takenAt)}</td><td>${a.score} / ${a.total}</td><td>${resultTag(a.passed)}</td></tr>`).join('')}</tbody></table></div></div>` : ''}
      </form>`;
    },

    slides() {
      const s = slides[at.slide];
      const last = at.slide === slides.length - 1;
      main.innerHTML = `<section aria-label="${t('slideOf', { n: at.slide + 1, total: slides.length })}">
        <div class="stage"><div class="slide">
          <div><h1>${esc(s.title)}</h1><ul class="points">${s.points.map(point).join('')}</ul>${at.slide === 8 || at.slide === 9 ? contact() : ''}</div>
          <div class="art">${Art(at.slide)}</div>
        </div><div class="caption" role="region" aria-label="${t('subtitles')}"><p id="caption" aria-live="polite"></p></div></div>
        <div class="strip">${slides.map((x, i) => `<button type="button" data-slide="${i}" class="${i < me.slidesDone ? 'done' : ''}" ${i === at.slide ? 'aria-current="step"' : ''}
          ${i > me.slidesDone ? 'disabled' : ''} aria-label="${t('slideOf', { n: i + 1, total: slides.length })}: ${esc(x.title)}" title="${esc(x.title)}"></button>`).join('')}</div>
        <div class="controls">
          <button class="btn" type="button" id="back">${t('back')}</button>
          <span class="actions"><button class="btn" type="button" id="play"></button><span class="muted">${at.slide + 1} / ${slides.length}</span></span>
          <button class="btn btn-primary" type="button" id="next" data-last="${last}"></button>
        </div></section>`;
      paintLine();
    },

    quiz() {
      main.innerHTML = `<form class="quiz" id="quiz" novalidate><div><h1>${t('quizTitle')}</h1><p>${t('quizIntro')}</p></div>
        ${quiz.map((q, i) => `<fieldset class="q" id="q${i}"><legend>${i + 1}. ${esc(q.text)}</legend>${q.options.map((o, j) =>
          `<label class="opt"><input type="radio" name="q${i}" value="${j}" ${answers[i] === j ? 'checked' : ''}><span>${esc(o)}</span></label>`).join('')}</fieldset>`).join('')}
        <p class="err" id="quiz-err" role="alert" hidden></p>
        <div class="actions"><button class="btn btn-primary" id="submit">${t('submit')}</button></div></form>`;
    },

    result() {
      const r = result;
      main.innerHTML = `<div class="result"><div class="verdict"><h1>${t(r.passed ? 'passTitle' : 'failTitle')}</h1>
          <p class="big">${t('outOf', { score: r.score, total: r.total })}</p><p>${r.passed ? t('passText', { name: esc(me.name) }) : t('failText')}</p></div>
        ${r.passed ? '' : `<ul class="review">${r.review.map(i => `<li><button type="button" data-review="${i}">${i + 1}. ${esc(slides[i].title)}</button></li>`).join('')}</ul>`}
        <div class="actions">${r.passed ? '' : `<button class="btn btn-primary" type="button" data-go="quiz">${t('retake')}</button>`}<button class="btn" type="button" data-go="home">${t('home')}</button></div>
        ${r.passed ? `<h2>${t('answers')}</h2><ol class="key">${quiz.map((q, i) => `<li><b>${esc(q.text)}</b>${r.correct[i] ? '' : `<p class="wrong">${t('yourAnswer')}: ${esc(q.options[answers[i]])}</p>`}<p>${esc(q.options[r.key[i]])}</p></li>`).join('')}</ol>` : ''}</div>`;
    },

    records() {
      const passed = people.filter(p => p.passed).length;
      main.innerHTML = `<div class="actions" style="justify-content:space-between"><div><h1>${t('records')}</h1><p class="muted">${t('summary', { passed, total: people.length })}</p></div>
          <span class="actions"><button class="btn" type="button" data-go="home">${t('home')}</button><a class="btn btn-primary" href="${Api.csvUrl}" download>${t('download')}</a></span></div>
        <div class="table-wrap" style="margin-top:24px"><table><thead><tr>${['name', 'mobile', 'result', 'score', 'date', 'attempts', 'slides', 'language', 'logins', 'lastLogin'].map(k => `<th>${t(k)}</th>`).join('')}</tr></thead>
        <tbody>${people.map(p => `<tr><td class="name">${esc(p.name) || '–'}</td><td>${p.phone}</td><td>${p.attempts ? resultTag(p.passed) : `<span class="tag">${t('notTaken')}</span>`}</td>
          <td>${p.score ?? '–'}${p.score === null ? '' : ` / ${p.total}`}</td><td>${p.passedAt || p.lastAttemptAt ? date(p.passedAt || p.lastAttemptAt) : '–'}</td><td>${p.attempts}</td><td>${p.slidesDone} / ${p.slideCount}</td><td>${LANGS[p.language]}</td><td>${p.logins}</td><td>${p.lastLoginAt ? date(p.lastLoginAt) : '–'}</td></tr>`).join('')
          || `<tr><td colspan="10">${t('noPeople')}</td></tr>`}</tbody></table></div>`;
    },
  };
  let people = [];

  // ---------------------------------------------------------------- sign-in
  function paintResend() {
    clearTimeout(gate.tick);
    const b = $('#resend');
    if (!b) return;
    const left = Math.ceil((gate.resendAt - Date.now()) / 1000);
    b.disabled = left > 0;
    b.textContent = left > 0 ? t('resendIn', { n: left }) : t('resend');
    if (left > 0) gate.tick = setTimeout(paintResend, 1000);
  }

  function otpError(key) {
    const el = $('#otp-err');
    if (!el) return;
    el.textContent = t(TEXT.en[key] ? key : 'server');
    el.hidden = false;
    const input = $('#otp input');
    input.setAttribute('aria-invalid', 'true');
    input.focus();
  }

  /** One sign-in request at a time; what went wrong shows under the field. */
  async function otpStep(fn) {
    if (gate.busy) return;
    gate.busy = true;
    $('#otp button').disabled = true;
    try { await fn(); }
    catch (e) { otpError(e.message); }
    gate.busy = false;
    if (view === 'gate') $('#otp button').disabled = false;
  }

  const sendCode = () => otpStep(async () => {
    let resendIn = 30;
    try { ({ resendIn } = await Api.sendCode(gate.phone)); }
    // After a reload the code from a moment ago still works, so ask for it instead of making them wait.
    catch (e) { if (e.message !== 'tooSoon' || gate.sent) throw e; }
    Object.assign(gate, { sent: true, code: '', resendAt: Date.now() + resendIn * 1000 });
    show('gate', { focus: false });
    $('#otp input').focus();
  });

  const verify = () => otpStep(async () => {
    await Api.signIn(gate.phone, gate.code);
    Object.assign(gate, { phone: '', sent: false, code: '', resendAt: 0 });
    await enter();
  });

  // ---------------------------------------------------------------- the player
  /** A point that starts with ✓ or ✗ is a do or a don't. */
  const point = p => {
    const mark = { '✓': 'do', '✗': 'dont' }[p[0]];
    return mark ? `<li class="${mark}"><b class="mark"><span aria-hidden="true">${p[0]}</span><span class="sr-only">${t(mark)}: </span></b>${esc(p.slice(2))}</li>` : `<li>${esc(p)}</li>`;
  };

  function paintLine() {
    const lines = slides[at.slide].captions;
    $('#caption').textContent = lines[at.line];
    main.querySelectorAll('.points li').forEach((li, i) => {
      li.classList.toggle('seen', i < at.line);
      li.classList.toggle('now', i === at.line - 1);
    });
    $('#back').disabled = at.slide === 0 && at.line === 0;
    $('#play').textContent = t(at.playing ? 'autoOn' : 'autoOff');
    $('#next').textContent = t(at.line === lines.length - 1 && $('#next').dataset.last === 'true' ? 'toQuiz' : 'next');
    clearTimeout(timer);
    // Reading time grows with the length of the line.
    if (at.playing) timer = setTimeout(() => next(true), 2500 + [...lines[at.line]].length * 70);
  }
  const stop = () => { clearTimeout(timer); at.playing = false; };

  function goSlide(i, line = 0) {
    at.slide = i;
    at.line = line;
    show('slides', { focus: false });
  }

  let moving = false;
  async function next(auto = false) {
    if (moving) return;
    if (at.line < slides[at.slide].captions.length - 1) { at.line++; return paintLine(); }
    const last = at.slide === slides.length - 1;
    if (auto && last) { stop(); return paintLine(); } // the person opens the quiz themselves
    moving = true;
    clearTimeout(timer);
    const had = document.activeElement?.id;
    const ok = await run(async () => {
      if (at.slide + 1 > me.slidesDone) { await Api.progress(at.slide + 1); me.slidesDone = at.slide + 1; }
      if (last) { await startQuiz(); return; }
      if (view === 'slides') goSlide(at.slide + 1);
    });
    moving = false;
    if (!ok && view === 'slides') { stop(); paintLine(); }
    if (had && view === 'slides') document.getElementById(had)?.focus({ preventScroll: true });
  }

  function back() {
    if (at.line > 0) { at.line--; return paintLine(); }
    if (at.slide > 0) goSlide(at.slide - 1, slides[at.slide - 1].captions.length - 1);
  }

  function openSlides(i) {
    at.playing = true;
    at.slide = i;
    at.line = 0;
    show('slides');
  }

  async function startQuiz() {
    quiz = await Api.quiz(lang);
    answers = Array(quiz.length).fill(null);
    show('quiz');
  }

  // ---------------------------------------------------------------- actions
  async function setLang(next) {
    const before = lang;
    lang = next;
    const ok = await run(async () => {
      if (me) {
        slides = await Api.slides(lang);
        if (quiz.length) quiz = await Api.quiz(lang);
        if (me.name) await Api.saveProfile(me.name, lang);
      }
    });
    if (!ok) lang = before;
    localStorage.setItem('posh.lang', lang);
    const typed = $('#home [name=name]')?.value;
    show(view, { focus: false });
    if (typed !== undefined && $('#home [name=name]')) $('#home [name=name]').value = typed;
  }

  $('#lang').innerHTML = Object.entries(LANGS).map(([id, name]) => `<option value="${id}" lang="${id}">${name}</option>`).join('');
  $('#lang').addEventListener('change', e => setLang(e.target.value));
  $('#brand').addEventListener('click', e => { if (me) { e.preventDefault(); goHome(); } });
  $('#records').addEventListener('click', () => run(async () => { people = await Api.people(); show('records'); }));
  $('#sign-out').addEventListener('click', () => run(async () => {
    await Api.signOut();
    me = null; quiz = []; answers = []; result = null; people = []; // nothing of theirs stays for the next person
    show('gate');
  }));
  const goHome = () => run(async () => { me = await Api.me(); show('home'); });

  main.addEventListener('change', async e => {
    if (e.target.name === 'lang') {
      await setLang(e.target.value);
      main.querySelector('[name=lang]:checked')?.focus({ preventScroll: true });
    } else if (e.target.closest('.q')) {
      const i = +e.target.name.slice(1);
      answers[i] = +e.target.value;
      $(`#q${i}`).classList.remove('missing');
    }
  });

  main.addEventListener('input', e => {
    if (e.target.closest('#otp')) gate[e.target.name] = e.target.value; // kept when the language changes
  });

  main.addEventListener('click', e => {
    const b = e.target.closest('button');
    if (!b) return;
    if (b.id === 'resend') sendCode();
    else if (b.id === 'change-number') { gate.sent = false; show('gate', { focus: false }); $('#otp input').focus(); }
    else if (b.id === 'next') next();
    else if (b.id === 'back') back();
    else if (b.id === 'play') { at.playing = !at.playing; paintLine(); }
    else if (b.dataset.slide) goSlide(+b.dataset.slide);
    else if (b.dataset.review) openSlides(+b.dataset.review);
    else if (b.dataset.go === 'quiz') run(startQuiz);
    else if (b.dataset.go === 'home') goHome();
  });

  main.addEventListener('submit', e => {
    e.preventDefault();
    if (e.target.id === 'otp') {
      if (gate.sent) { gate.code = gate.code.replace(/\D/g, ''); verify(); } else sendCode();
    } else if (e.target.id === 'home') {
      const go = e.submitter?.value;
      const input = e.target.elements.name;
      const name = input ? input.value.trim() : me.name;
      if (!name) { $('#name-err').hidden = false; input.setAttribute('aria-invalid', 'true'); input.focus(); return; }
      run(async () => {
        await Api.saveProfile(name, lang);
        me.name = name;
        if (go === 'quiz') await startQuiz();
        else openSlides(go === 'again' ? 0 : Math.min(me.slidesDone, slides.length - 1));
      });
    } else if (e.target.id === 'quiz') {
      const left = answers.map((a, i) => a === null ? i : -1).filter(i => i >= 0);
      if (left.length) {
        left.forEach(i => $(`#q${i}`).classList.add('missing'));
        $('#quiz-err').textContent = t('unanswered', { n: left.length });
        $('#quiz-err').hidden = false;
        $(`#q${left[0]} input`).focus();
        return;
      }
      $('#submit').disabled = true;
      run(async () => { result = await Api.submit(lang, answers); show('result'); }).then(ok => { if (!ok && $('#submit')) $('#submit').disabled = false; });
    }
  });

  document.addEventListener('keydown', e => {
    if (view !== 'slides' || e.target.closest('select, input') || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === 'ArrowRight') next();
    else if (e.key === 'ArrowLeft') back();
  });

  /** Loads the signed-in person and opens their start page. */
  async function enter() {
    me = await Api.me();
    // A returning person keeps their language; a first-time one keeps what they picked before signing in.
    if (me.name && !saved && LANGS[me.language]) lang = me.language;
    slides = await Api.slides(lang);
    show('home', { focus: false });
  }

  (async () => {
    chrome();
    main.innerHTML = `<p>${t('loading')}</p>`;
    try { await enter(); }
    catch (e) {
      me = null;
      show('gate', { focus: false });
      if (!(e instanceof Api.AuthError)) toast(t(TEXT.en[e.message] ? e.message : 'server'));
    }
  })();
})();
