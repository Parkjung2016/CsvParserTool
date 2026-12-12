const sections = [...document.querySelectorAll('nav a[href^="#"]')].map(link => ({
  link,
  section: document.getElementById(link.hash.slice(1))
}));
const header = document.querySelector('.site-header');
const progress = document.querySelector('.scroll-progress');
const mascot = document.querySelector('.mascot-frame');
const mascotPoster = document.querySelector('.hero-mascot');
const hero = document.querySelector('.hero');
const heroTrack = document.querySelector('.hero-track');
const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
const compactScreen = window.matchMedia('(max-width: 48rem)');
const mascotAtlases = {
  mobile: { url: 'mascot-wave-mobile.webp', frames: 20, columns: 5, rows: 4 },
  desktop: { url: 'mascot-wave-desktop.webp', frames: 39, columns: 8, rows: 5 }
};
let atlas = null;
let atlasRequest = 0;
let pinDistance = 0;
let pinStart = 0;
let lastFrame = -1;
let frameRequested = false;
let activeSection = null;

function layoutHero() {
  const headerHeight = header.offsetHeight;
  const viewportHeight = window.innerHeight;
  const heroHeight = hero.offsetHeight;
  // On short screens, let the hero scroll until all its content can be reached.
  const pinTop = Math.min(headerHeight, viewportHeight - heroHeight);
  pinStart = Math.max(0, heroTrack.getBoundingClientRect().top + window.scrollY - pinTop);
  pinDistance = atlas ? Math.min(viewportHeight * .56, compactScreen.matches ? 220 : 480) : 0;
  heroTrack.classList.toggle('is-pinned', pinDistance > 0);
  heroTrack.style.setProperty('--hero-pin-top', pinTop + 'px');
  heroTrack.style.setProperty('--pin-distance', pinDistance + 'px');
  scheduleScrollUpdate();
}

async function loadMascot() {
  const request = ++atlasRequest;
  if (!reducedMotion.matches) {
    const next = compactScreen.matches ? mascotAtlases.mobile : mascotAtlases.desktop;
    if (next === atlas) return;
    try {
      const image = new Image();
      image.src = next.url;
      await image.decode();
      if (request !== atlasRequest) return;
      atlas = next;
      lastFrame = -1;
      mascot.style.backgroundImage = `url("${image.src}")`;
      mascot.style.backgroundSize = `${next.columns * 100}% ${next.rows * 100}%`;
      mascot.hidden = false;
      mascotPoster.hidden = true;
      layoutHero();
      return;
    } catch {
      if (request !== atlasRequest) return;
    }
  }
  atlas = null;
  mascot.hidden = true;
  mascotPoster.hidden = false;
  layoutHero();
}

function updateMascot(scroll) {
  if (!atlas) return;
  // Short viewports begin the wave as the character comes into view.
  const lead = compactScreen.matches ? Math.min(pinStart, 85) : 0;
  const position = Math.max(0, Math.min(1, (scroll - pinStart + lead) / (pinDistance + lead)));
  const frame = Math.round(position * (atlas.frames - 1));
  if (frame === lastFrame) return;
  lastFrame = frame;
  const column = frame % atlas.columns;
  const row = Math.floor(frame / atlas.columns);
  mascot.style.backgroundPosition =
    `${column * 100 / (atlas.columns - 1)}% ${row * 100 / (atlas.rows - 1)}%`;
}

function updateScroll() {
  frameRequested = false;
  const range = document.documentElement.scrollHeight - window.innerHeight;
  const scroll = Math.max(0, window.scrollY);
  const headerHeight = header.offsetHeight;
  let active = null;
  for (const entry of sections) {
    if (entry.section.getBoundingClientRect().top <= headerHeight + 32) active = entry;
  }
  if (range > 0 && scroll >= range - 2) active = sections.at(-1);
  progress.style.setProperty('--scroll-progress', range > 0 ? Math.min(scroll / range, 1) : 0);
  updateMascot(scroll);
  if (activeSection !== active) {
    activeSection?.link.removeAttribute('aria-current');
    active?.link.setAttribute('aria-current', 'location');
    activeSection = active;
  }
}

function scheduleScrollUpdate() {
  if (frameRequested) return;
  frameRequested = true;
  requestAnimationFrame(updateScroll);
}

window.addEventListener('scroll', scheduleScrollUpdate, { passive: true });
window.addEventListener('resize', layoutHero);
reducedMotion.addEventListener('change', loadMascot);
compactScreen.addEventListener('change', loadMascot);
if ('ResizeObserver' in window) {
  const heroResize = new ResizeObserver(layoutHero);
  heroResize.observe(hero);
  heroResize.observe(header);
}
loadMascot();
scheduleScrollUpdate();

if ('IntersectionObserver' in window) {
  const reveal = new IntersectionObserver((entries, observer) => {
    for (const { isIntersecting, target } of entries) {
      if (!isIntersecting) continue;
      target.classList.add('is-revealed');
      observer.unobserve(target);
    }
  }, { threshold: 0.12 });
  document.querySelectorAll('[data-reveal]').forEach(section => reveal.observe(section));
}

const examples = {
  ref: {
    file: 'DT_Character.xlsx',
    field: 'MoveSpeed',
    type: 'ref CharacterStat.Speed',
    value: '1',
    description: 'CharacterStat에서 Id가 1인 행의 Speed 값을 가져옵니다.'
  },
  keyref: {
    file: 'DT_Character.xlsx',
    field: 'StatId',
    type: 'keyref StatDefinition.StatId',
    value: 'Health',
    description: 'Health를 그대로 저장하고 StatDefinition의 StatId에 해당 값이 있는지 검사합니다.'
  }
};
const exampleOptions = document.querySelector('.example-options');
const exampleButtons = [...exampleOptions.querySelectorAll('button[data-example]')];
exampleOptions.hidden = false;
for (const button of exampleButtons) {
  button.addEventListener('click', () => {
    const example = examples[button.dataset.example];
    for (const [key, value] of Object.entries(example)) {
      document.getElementById('example-' + key).textContent = value;
    }
    for (const option of exampleButtons) option.setAttribute('aria-pressed', String(option === button));
    layoutHero();
  });
}

const copy = document.querySelector('.copy-command');
if (navigator.clipboard?.writeText) {
  let resetCopyLabel;
  copy.hidden = false;
  copy.addEventListener('click', async () => {
    const status = document.getElementById('copy-status');
    clearTimeout(resetCopyLabel);
    try {
      await navigator.clipboard.writeText(document.getElementById('cli-command').textContent);
      copy.textContent = '복사됨';
      status.textContent = 'CLI 명령을 복사했습니다.';
    } catch {
      copy.textContent = '다시 시도';
      status.textContent = '복사 권한을 확인하거나 명령을 직접 선택해 복사하세요.';
    }
    resetCopyLabel = setTimeout(() => { copy.textContent = '복사'; }, 2000);
  });
}
