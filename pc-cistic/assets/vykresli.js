// Vykreslí ikonu aplikace a obrázky do okna z vektorů níže.
// Spuštění: node pc-cistic/assets/vykresli.js (potřebuje Playwright s Chromiem)
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const out = path.join(__dirname, '..', 'src', 'Assets');

const source = name => 'data:image/png;base64,' + fs.readFileSync(path.join(__dirname, 'zdroj', name)).toString('base64');
const face = source('oblicej.png'), smallFace = source('oblicej-maly.png');

const defs = `<defs>
  <linearGradient id="silver" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset=".5" stop-color="#dfe5ec"/><stop offset="1" stop-color="#98a5b3"/></linearGradient>
  <linearGradient id="red" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff4a3d"/><stop offset="1" stop-color="#c4170f"/></linearGradient>
  <radialGradient id="dark" cx=".5" cy=".46" r=".72"><stop offset=".55" stop-color="#07080b" stop-opacity="0"/><stop offset="1" stop-color="#07080b" stop-opacity=".95"/></radialGradient>
  <clipPath id="tile"><rect x="4" y="4" width="248" height="248" rx="56"/></clipPath>
</defs>`;

// Škrábanec: dlouhý klín s roztřepenými okraji. Náhoda má pevné semínko, aby obrázek vyšel pokaždé stejně.
function claw(x1, y1, x2, y2, width, seed) {
  let state = seed;
  const random = () => (state = (state * 16807) % 2147483647) / 2147483647;
  const length = Math.hypot(x2 - x1, y2 - y1), nx = -(y2 - y1) / length, ny = (x2 - x1) / length;
  const left = [], right = [], steps = Math.round(length / 5);
  for (let i = 0; i <= steps; i++) {
    const t = i / steps, half = width / 2 * Math.sin(Math.PI * Math.pow(t, .75)) * (.8 + random() * .4);
    const tear = side => half + (random() > .78 ? width * .28 * random() * Math.sin(Math.PI * t) : 0) * side;
    const x = x1 + (x2 - x1) * t, y = y1 + (y2 - y1) * t, a = tear(1), b = tear(1);
    left.push(`${(x + nx * a).toFixed(1)} ${(y + ny * a).toFixed(1)}`);
    right.unshift(`${(x - nx * b).toFixed(1)} ${(y - ny * b).toFixed(1)}`);
  }
  return `<path d="M${left.concat(right).join('L')}Z" fill="url(#red)"/>`;
}

const app = size => `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 256 256">${defs}
  <g clip-path="url(#tile)"><rect width="256" height="256" fill="#07080b"/>${size >= 64
    ? `<image href="${face}" x="2" y="6" width="256" height="256"/><rect width="256" height="256" fill="url(#dark)"/>` +
      claw(92, -6, -8, 116, 15, 11) + claw(58, -8, -10, 70, 12, 29) + claw(262, 172, 178, 262, 15, 47) + claw(264, 212, 214, 264, 11, 5)
    : `<image href="${smallFace}" x="0" y="0" width="256" height="256"/>`}</g>
  <rect x="${size >= 64 ? 7 : 9}" y="${size >= 64 ? 7 : 9}" width="${size >= 64 ? 242 : 238}" height="${size >= 64 ? 242 : 238}" rx="${size >= 64 ? 53 : 50}" fill="none" stroke="#e3271d" stroke-width="${size >= 64 ? 6 : 12}"/></svg>`;

const logo = `<svg xmlns="http://www.w3.org/2000/svg" width="1080" height="330" viewBox="0 0 360 110">${defs}
  ${claw(118, 0, 40, 108, 13, 17)}${claw(150, 2, 74, 110, 15, 71)}${claw(178, 6, 118, 92, 10, 23)}
  <g font-family="Barlow Condensed" font-style="italic" font-weight="900" font-size="62" letter-spacing="-.6" stroke="#0b0d11" stroke-width="5" paint-order="stroke" stroke-linejoin="round">
    <text x="14" y="74"><tspan fill="url(#silver)">KLIMA</tspan><tspan fill="url(#red)">MONSTER</tspan></text></g>
  <path d="M10 89L120 84L128 82L236 82L228 85L330 82L236 88L222 91L226 87L132 89L120 93L122 89Z" fill="#e9eef4"/></svg>`;

// Čárové ikony úkonů na mřížce 24 × 24.
const line = {
  docasne: 'M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9 13h6M9 17h3',
  prohlizec: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M3 12h18M12 3c5 5.5 5 12.5 0 18M12 3c-5 5.5-5 12.5 0 18',
  kos: 'M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v5M14 11v5',
  chyby: 'M12 4L2.8 20h18.4zM12 10v4.5M12 17.4v.1',
  aktualizace: 'M12 3v12M7 10.5l5 5l5-5M4 20h16',
  soucasti: 'M12 3l9 5l-9 5l-9-5zM3 12.5l9 5l9-5M3 17l9 5l9-5',
  malware: 'M12 3l8 3v6c0 5-3.5 8-8 9.5C7.5 20 4 17 4 12V6zM8.5 12l2.5 2.5l4.5-5',
  disky: 'M4 14l2.5-9h11L20 14M4 14h16v6H4zM8 17h.1M16 17h-4',
  vykon: 'M13 2L4.5 13.5H11L10 22l9-12h-6.5z',
  efekty: 'M12 3l2 6.5L20.5 12L14 14.5L12 21l-2-6.5L3.5 12L10 9.5zM19 3v4M17 5h4',
  obnova: 'M4 12a8 8 0 1 0 2.6-5.9M4 4v4.5h4.5M12 8v4.5l3 2',
  tyden: 'M5 5h14a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1M4 10h16M8 3v4M16 3v4M9 15l2 2l4-4',
};
const icon = d => `<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96" viewBox="0 0 24 24" fill="none" stroke="#dbe8f4" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${d}"/></svg>`;

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage();
  const render = async (markup, size) => {
    await page.setViewportSize({ width: size, height: size });
    await page.setContent(`<style>*{margin:0}svg{display:block}</style>${markup}`);
    return page.screenshot({ omitBackground: true });
  };
  for (const [name, d] of Object.entries(line)) fs.writeFileSync(path.join(out, name + '.png'), await render(icon(d), 96));
  fs.copyFileSync(path.join(__dirname, 'zdroj', 'hlava.png'), path.join(out, 'prisera.png'));
  await page.setViewportSize({ width: 1080, height: 330 });
  await page.setContent(`<style>@import url("https://fonts.googleapis.com/css2?family=Barlow+Condensed:ital,wght@1,900&display=block");*{margin:0}svg{display:block}</style>${logo}`);
  await page.waitForLoadState('networkidle');
  if (!await page.evaluate(() => document.fonts.load('italic 900 62px "Barlow Condensed"').then(f => f.length)))
    throw new Error('Písmo loga se nenačetlo.');
  fs.writeFileSync(path.join(out, 'logo.png'), await page.screenshot({ omitBackground: true }));

  // ICO se skládá z PNG v jednotlivých velikostech, aby byla ostrá i malá ikona na liště.
  const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
  const images = [];
  for (const size of sizes) images.push(await render(app(size), size));
  const head = Buffer.alloc(6 + 16 * sizes.length);
  head.writeUInt16LE(1, 2);
  head.writeUInt16LE(sizes.length, 4);
  let offset = head.length;
  sizes.forEach((size, i) => {
    const at = 6 + 16 * i;
    head[at] = head[at + 1] = size % 256;
    head.writeUInt16LE(1, at + 4);
    head.writeUInt16LE(32, at + 6);
    head.writeUInt32LE(images[i].length, at + 8);
    head.writeUInt32LE(offset, at + 12);
    offset += images[i].length;
  });
  fs.writeFileSync(path.join(__dirname, '..', 'src', 'app.ico'), Buffer.concat([head, ...images]));

  if (process.argv[2]) { // náhled všech obrázků pohromadě
    await page.setViewportSize({ width: 1000, height: 520 });
    await page.setContent(`<style>@import url("https://fonts.googleapis.com/css2?family=Barlow+Condensed:ital,wght@1,900&display=block");svg{vertical-align:middle;margin:6px}</style>
      <body style="margin:16px;background:#0d0f13">${app(256)}${logo.replace('width="1080" height="330"', 'width="620" height="190"')}
      <div>${[128, 64, 48, 40, 32, 24, 20, 16].map(app).join('')}</div>
      <div>${Object.values(line).map(icon).join('').replaceAll('width="96" height="96"', 'width="48" height="48"')}</div>`);
    await page.waitForLoadState('networkidle');
    await page.screenshot({ path: process.argv[2] });
  }
  await browser.close();
})();
