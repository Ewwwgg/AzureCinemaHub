const fs = require('node:fs');
const assert = require('node:assert/strict');

const base = process.env.CINEMA_BASE;
if (new URL(base).hostname !== '127.0.0.1') throw new Error('Local only.');
const token = s => s.match(/name="__RequestVerificationToken" type="hidden" value="([^"]+)"/)?.[1];
const headers = {};
function setCookie(res) {
  for (const value of res.headers.getSetCookie()) {
    const pair = value.split(';')[0];
    headers[pair.split('=')[0]] = pair;
  }
}
async function fetchApp(path, options = {}) {
  const res = await fetch(base + path, { ...options, redirect: 'manual',
    headers: { ...options.headers, Cookie: Object.values(headers).join('; ') } });
  setCookie(res);
  return res;
}
(async () => {
  const loginToken = token(await (await fetchApp('/Account/Login')).text());
  assert.ok(loginToken);
  assert.equal((await fetchApp('/Account/Login', { method: 'POST', body: new URLSearchParams({
    Password: process.env.CINEMA_ADMIN_PASSWORD, __RequestVerificationToken: loginToken
  })})).status, 302);
  const demos = [
    ['Тиха орбіта', 'Вісім секунд на орбіті: мінімалістична анімація, де космос звучить тишею.', 'orbit.mp4'],
    ['Північний маяк', 'Коротка графічна історія про світло, яке веде крізь темряву.', 'lighthouse.mp4'],
    ['Останній сигнал', 'Абстрактна нічна трансляція для навчальної колекції Azure Cinema Hub.', 'signal.mp4']
  ];

  for (const [title, description, file] of demos) {
    const candidate = await (await fetchApp('/Movies/Index?q='+encodeURIComponent(title))).text();
    const encoded = Array.from(title, ch => ch.charCodeAt(0) > 127 ? '&#x'+ch.charCodeAt(0).toString(16).toUpperCase()+';' : ch).join('');
    if (process.env.CINEMA_EXPECT_STORAGE_FAILURE !== 'true' && [title,encoded].some(heading => candidate.includes('>'+heading+'</a></h3>'))) continue;
    const form = new FormData();
    form.set('Title', title);
    form.set('Description', description);
    form.set('Video', new Blob([fs.readFileSync('demos/'+file)],{type:'video/mp4'}), file);
    const addPage = await fetchApp('/Movies/Create');
    assert.equal(addPage.status,200);
    form.set('__RequestVerificationToken',token(await addPage.text()));
    const r = await fetchApp('/Movies/Create', { method:'POST', body: form });
    if (process.env.CINEMA_EXPECT_STORAGE_FAILURE === 'true') {
      assert.equal(r.status,200);
      const html = await r.text();
      const encodedError=Array.from('Не вдалося завантажити відео.', ch => ch.charCodeAt(0)>127?'&#x'+ch.charCodeAt(0).toString(16).toUpperCase()+';':ch).join('');
      assert.ok(html.includes(encodedError) || html.includes('Не вдалося завантажити відео.'));
      console.log('PASS: isolated Azurite outage returns a safe upload error');
      return;
    }
    assert.equal(r.status,302);
    console.log('Uploaded original demo:', title);
  }
})().catch(e => { console.error('Seed failed', e.message); process.exitCode=1; });
