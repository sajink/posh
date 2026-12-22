// One picture per slide, drawn from the same few parts: people, speech bubbles and office objects.
const Art = (() => {
  const Y = '#F5B83D', W = '#FFFFFF', S = '#A9BBF2', R = '#E8705F', G = '#6CC7A1', D = '#141C48', M = '#3A4890';
  const SKIN = ['#C98B62', '#A66A45', '#E0AD85'], HAIR = '#1B1430';

  /** Head and shoulders, feet of the bust at y. hair: long, bun or short. */
  const person = (x, y, { shirt = Y, skin = 0, hair = 'short', s = 1 } = {}) => `<g transform="translate(${x} ${y}) scale(${s})">
    ${hair === 'long' ? `<path fill="${HAIR}" d="M-27-88a27 27 0 0 1 54 0v44h-54Z"/>` : hair === 'bun' ? `<circle cy="-120" r="12" fill="${HAIR}"/>` : ''}
    <path fill="${shirt}" d="M-46 0v-14a32 32 0 0 1 32-32h28a32 32 0 0 1 32 32V0Z"/>
    <path fill="${SKIN[skin]}" d="M-9-62H9v18a9 9 0 0 1-18 0Z"/><circle cy="-82" r="23" fill="${SKIN[skin]}"/>
    <path fill="${HAIR}" d="M-25-82a25 26 0 0 1 50 0c-8-3-13-8-16-13-8 8-20 12-34 13Z"/></g>`;
  const bubble = (x, y, w, h, fill, inner = '', left = true) => `<g transform="translate(${x} ${y})">
    <path fill="${fill}" d="M${left ? `20 ${h - 4}l-6 24 28-24` : `${w - 20} ${h - 4}l6 24-28-24`}Z"/><rect width="${w}" height="${h}" rx="16" fill="${fill}"/>${inner}</g>`;
  const line = (x, y, w, c = D) => `<rect x="${x}" y="${y}" width="${w}" height="7" rx="3.500" fill="${c}"/>`;
  const tick = (x, y, c = W, k = 1) => `<path d="m${x} ${y} ${8 * k} ${8 * k} ${16 * k}-${17 * k}" fill="none" stroke="${c}" stroke-width="${5 * k}" stroke-linecap="round" stroke-linejoin="round"/>`;
  const cross = (x, y, c = W) => `<path d="m${x} ${y} 16 16m0-16-16 16" stroke="${c}" stroke-width="5" stroke-linecap="round"/>`;
  const ground = `<rect x="20" y="270" width="360" height="6" rx="3" fill="${M}"/>`;

  const scenes = [
    // everyone safe: a group under one bubble
    () => bubble(110, 24, 180, 78, W, tick(78, 42, G, 1.500)) + person(80, 270, { shirt: S, skin: 1 }) + person(160, 270, { hair: 'long' }) + person(240, 270, { shirt: G, skin: 2, hair: 'bun' }) + person(320, 270, { shirt: R, skin: 1 }),
    // the law: court building and the Act
    () => `<path fill="${W}" d="m130 40 104 56H26Z"/><rect x="34" y="104" width="192" height="14" fill="${S}"/>${[46, 92, 138, 184].map(x => `<rect x="${x}" y="126" width="28" height="122" fill="${W}"/>`).join('')}<rect x="26" y="254" width="208" height="16" fill="${S}"/><circle cx="130" cy="76" r="10" fill="${Y}"/>
      <rect x="256" y="112" width="116" height="158" rx="8" fill="${Y}"/><rect x="256" y="112" width="16" height="158" rx="6" fill="#D6941A"/>${line(288, 142, 66)}${line(288, 160, 48)}<circle cx="318" cy="220" r="20" fill="${D}"/>${tick(307, 220, Y)}`,
    // five kinds: hand, request, words, picture, anything else
    () => [['M-10 14V-6a4 4 0 0 1 8 0v-8a4 4 0 0 1 8 0v8a4 4 0 0 1 8 0v14c0 10-6 16-14 16-6 0-10-4-14-10l-8-10c-2-4 4-8 7-4Z', 84, 84, R], ['M0 18C-30-2-14-24 0-10 14-24 30-2 0 18Z', 200, 84, Y], ['M-18-14h36v22H-4l-10 10V8h-4Z', 316, 84, S], ['M-20-16h40v32h-40ZM-16 12l10-14 8 9 6-6 8 11Z', 142, 206, G], ['M-20-4h8v8h-8ZM-4-4h8v8h-8ZM12-4h8v8h-8Z', 258, 206, W]]
      .map(([d, x, y, c]) => `<circle cx="${x}" cy="${y}" r="50" fill="${c}"/><path transform="translate(${x} ${y}) scale(1.300)" fill="${D}" fill-rule="evenodd" d="${d}"/>`).join(''),
    // pressure: a senior figure looming over a junior one
    () => bubble(196, 20, 130, 66, R, `<path d="M28 44 52 22l16 14 32-24m0 0H82m18 0v18" transform="translate(0 6)" fill="none" stroke="${W}" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/>`, false) + person(280, 270, { shirt: D, s: 1.550, skin: 2 }) + person(110, 270, { hair: 'long', s: .95 }),
    // unwelcome: no means no
    () => person(100, 270, { shirt: S, skin: 2 }) + person(300, 270, { hair: 'long', skin: 1 }) + bubble(40, 40, 120, 74, S, line(24, 26, 72) + line(24, 43, 46)) + bubble(232, 40, 120, 74, R, cross(52, 29), false) + `<path d="M200 130v140" stroke="${W}" stroke-width="6" stroke-dasharray="4 16" stroke-linecap="round"/>`,
    // everywhere: office, vehicle, phone
    () => `<rect x="30" y="60" width="120" height="210" fill="${S}"/>${[84, 124, 164, 204].map(y => [48, 82, 116].map(x => `<rect x="${x}" y="${y}" width="18" height="22" fill="${x + y === 206 || y === 164 && x === 116 ? Y : D}"/>`).join('')).join('')}
      <path fill="${Y}" d="M176 194a14 14 0 0 1 14-14h74l28 34v40H176Z"/><path fill="${D}" d="M190 192h30v22h-30ZM230 192h30l17 22h-47Z"/><circle cx="204" cy="256" r="15" fill="${W}"/><circle cx="264" cy="256" r="15" fill="${W}"/>
      <rect x="312" y="118" width="66" height="122" rx="12" fill="${W}"/><rect x="319" y="130" width="52" height="96" rx="4" fill="${M}"/>` + bubble(300, 40, 74, 48, G, line(15, 20, 44), false),
    // who is protected: many kinds of worker under one shelter
    () => `<path fill="${Y}" d="M200 26c96 0 164 50 176 110H24C36 76 104 26 200 26Z"/><path d="M200 26v-10" stroke="${Y}" stroke-width="8" stroke-linecap="round"/><path fill="#D6941A" d="M200 26c30 0 52 50 56 110H144c4-60 26-110 56-110Z"/>` + person(76, 270, { hair: 'long', shirt: S, s: .85 }) + person(160, 270, { hair: 'bun', shirt: W, skin: 1, s: .85 }) + person(244, 270, { hair: 'long', shirt: G, skin: 2, s: .85 }) + person(328, 270, { hair: 'bun', shirt: R, s: .85 }),
    // act: note it, report it, stand together
    () => `<rect x="236" y="36" width="126" height="150" rx="10" fill="${W}"/>${[66, 100, 134].map((y, i) => `<circle cx="262" cy="${y}" r="11" fill="${[Y, S, G][i]}"/>${line(284, y - 4, 58)}`).join('')}` + bubble(44, 48, 130, 70, Y, line(24, 24, 82) + line(24, 41, 54)) + person(96, 270, { hair: 'long', shirt: R }) + person(176, 270, { shirt: S, skin: 1 }),
    // the committee at its table, one member from outside
    () => person(84, 214, { shirt: S, skin: 1, hair: 'long', s: .85 }) + person(160, 214, { shirt: Y, hair: 'bun', s: 1.050 }) + person(236, 214, { shirt: G, skin: 2, s: .85 }) + person(330, 214, { shirt: R, hair: 'long', skin: 1, s: .85 }) + `<rect x="30" y="212" width="250" height="20" rx="6" fill="${W}"/><rect x="292" y="212" width="78" height="20" rx="6" fill="${Y}"/><path fill="${S}" d="M50 232h16v38H50ZM244 232h16v38h-16ZM322 232h16v38h-16Z"/>`,
    // the path of a complaint, with its limits in days and months
    () => `<path d="M64 74h210a50 50 0 0 1 0 96H126a50 50 0 0 0 0 96h196" transform="translate(0 -16)" fill="none" stroke="${M}" stroke-width="16" stroke-linecap="round"/>${[[64, 58, '3', Y, 32], [272, 58, '90', S, 36], [126, 154, '10', G, 32], [310, 250, '60', W, 34]].map(([x, y, n, c, r]) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${c}"/><text x="${x}" y="${y + 10}" text-anchor="middle" font-size="30" font-weight="700" fill="${D}">${n}</text>`).join('')}`,
    // confidential: a locked file
    () => `<path fill="${Y}" d="M60 70h100l22 26h158a12 12 0 0 1 12 12v150a12 12 0 0 1-12 12H60a12 12 0 0 1-12-12V82a12 12 0 0 1 12-12Z"/><rect x="48" y="122" width="304" height="148" rx="12" fill="#FFD27A"/><path d="M172 182v-20a28 28 0 0 1 56 0v20" fill="none" stroke="${D}" stroke-width="12"/><rect x="154" y="178" width="92" height="70" rx="12" fill="${D}"/><circle cx="200" cy="206" r="9" fill="${Y}"/><path d="M200 208v18" stroke="${Y}" stroke-width="7" stroke-linecap="round"/>`,
    // consequences on one side, your part on the other
    () => `<path d="M200 60v196M76 88h248" stroke="${W}" stroke-width="9" stroke-linecap="round"/><circle cx="200" cy="54" r="14" fill="${Y}"/><path d="m76 90-38 84h76ZM324 90l-38 84h76Z" fill="none" stroke="${S}" stroke-width="4"/><path fill="${R}" d="M30 174h92a46 40 0 0 1-92 0Z"/><path fill="${G}" d="M278 174h92a46 40 0 0 1-92 0Z"/>${cross(68, 184)}${tick(312, 194)}<rect x="140" y="254" width="120" height="16" rx="8" fill="${W}"/>`,
  ];
  return i => `<svg viewBox="0 0 400 290" aria-hidden="true" focusable="false">${i === 1 || i === 2 || i === 9 || i === 10 ? '' : ground}${scenes[i]?.() ?? ''}</svg>`;
})();
