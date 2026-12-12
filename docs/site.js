const sections = [...document.querySelectorAll('nav a[href^="#"]')].map(link => ({
  link,
  section: document.getElementById(link.hash.slice(1))
}));
const header = document.querySelector('.site-header');
const progress = document.querySelector('.scroll-progress');
let frameRequested = false;

function updateScroll() {
  frameRequested = false;
  const range = document.documentElement.scrollHeight - window.innerHeight;
  const scroll = Math.max(0, window.scrollY);
  progress.style.setProperty('--scroll-progress', range > 0 ? Math.min(scroll / range, 1) : 0);

  let active = null;
  for (const entry of sections) {
    if (entry.section.getBoundingClientRect().top <= header.offsetHeight + 32) active = entry;
  }
  if (range > 0 && scroll >= range - 2) active = sections.at(-1);
  for (const entry of sections) {
    if (entry === active) entry.link.setAttribute('aria-current', 'location');
    else entry.link.removeAttribute('aria-current');
  }
}

function scheduleScrollUpdate() {
  if (frameRequested) return;
  frameRequested = true;
  requestAnimationFrame(updateScroll);
}

window.addEventListener('scroll', scheduleScrollUpdate, { passive: true });
window.addEventListener('resize', scheduleScrollUpdate);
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
    scheduleScrollUpdate();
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
