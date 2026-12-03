import {
  CategoryScale,
  Chart,
  Filler,
  LinearScale,
  LineController,
  LineElement,
  PointElement,
  Tooltip,
} from 'chart.js';
import { createPath, deletePath, getPaths, type FlightPath, type PriceSnapshot } from './api';
import { initAuth, signIn, signOut } from './auth';
import './style.css';

Chart.register(LineController, LineElement, PointElement, LinearScale, CategoryScale, Tooltip, Filler);

const MAX_PATHS = 5;
const app = document.getElementById('app')!;
const userArea = document.getElementById('user-area')!;
const charts: Chart[] = [];

function esc(value: unknown): string {
  return String(value).replace(/[&<>"']/g, (c) =>
    ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!,
  );
}

function money(amount: number, currency: string): string {
  return new Intl.NumberFormat(undefined, { style: 'currency', currency, maximumFractionDigits: 0 }).format(amount);
}

function fmtDate(iso: string): string {
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}

function todayIso(): string {
  const d = new Date();
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
}

/** Least-squares slope in price per day. */
function trend(prices: PriceSnapshot[]): { label: string; cls: string } {
  if (prices.length < 2) return { label: 'Not enough data yet', cls: 'flat' };
  const xs = prices.map((p) => new Date(p.checkedOn).getTime() / 86_400_000);
  const ys = prices.map((p) => p.lowestPrice);
  const mx = xs.reduce((a, b) => a + b) / xs.length;
  const my = ys.reduce((a, b) => a + b) / ys.length;
  const num = xs.reduce((s, x, i) => s + (x - mx) * (ys[i] - my), 0);
  const den = xs.reduce((s, x) => s + (x - mx) ** 2, 0);
  const slope = den === 0 ? 0 : num / den;
  const perWeek = money(Math.abs(slope * 7), prices[0].currency);
  if (Math.abs(slope) < 0.5) return { label: 'Holding steady', cls: 'flat' };
  return slope > 0
    ? { label: `Trending up ~${perWeek}/week`, cls: 'up' }
    : { label: `Trending down ~${perWeek}/week`, cls: 'down' };
}

function renderSignedOut(): void {
  userArea.innerHTML = '';
  app.innerHTML = `
    <section class="card center">
      <h2>Track flight prices, ad-free.</h2>
      <p>Sign in to follow up to ${MAX_PATHS} routes and see how prices trend each day.</p>
      <button id="sign-in" class="primary">Sign in with Microsoft</button>
    </section>`;
  document.getElementById('sign-in')!.addEventListener('click', () => signIn());
}

function renderUser(name: string): void {
  userArea.innerHTML = `<span class="user-name">${esc(name)}</span><button id="sign-out" class="link">Sign out</button>`;
  document.getElementById('sign-out')!.addEventListener('click', () => signOut());
}

function pathCard(p: FlightPath): string {
  const latest = p.prices.at(-1);
  const low = p.prices.reduce<PriceSnapshot | undefined>((m, s) => (!m || s.lowestPrice < m.lowestPrice ? s : m), undefined);
  const t = trend(p.prices);
  const dates = p.returnDate
    ? `${fmtDate(p.departureDate)} &rarr; ${fmtDate(p.returnDate)}`
    : `${fmtDate(p.departureDate)} (one way)`;

  return `
    <article class="card path">
      <div class="path-head">
        <div>
          <h3>${esc(p.origin)} &rarr; ${esc(p.destination)}</h3>
          <div class="muted">${dates} &middot; ${p.adults} adult${p.adults > 1 ? 's' : ''}</div>
        </div>
        <button class="danger small" data-delete="${p.id}" title="Delete this route and its price history">Booked / Delete</button>
      </div>
      ${
        latest
          ? `<div class="stats">
              <div><span class="label">Today's lowest</span><span class="value">${money(latest.lowestPrice, latest.currency)}</span><span class="muted">${esc(latest.airline)}</span></div>
              <div><span class="label">Lowest in period</span><span class="value">${money(low!.lowestPrice, low!.currency)}</span><span class="muted">${esc(low!.airline)} &middot; ${fmtDate(low!.checkedOn)}</span></div>
              <div><span class="label">Trend</span><span class="value trend ${t.cls}">${esc(t.label)}</span></div>
            </div>
            <div class="chart-wrap"><canvas data-chart="${p.id}"></canvas></div>`
          : `<p class="muted">No prices collected yet. The next check runs tomorrow morning.</p>`
      }
    </article>`;
}

function addForm(count: number): string {
  if (count >= MAX_PATHS) {
    return `<section class="card"><p class="muted">You're tracking the maximum of ${MAX_PATHS} routes. Delete one to add another.</p></section>`;
  }
  const today = todayIso();
  return `
    <section class="card">
      <h2>Track a new route <span class="muted">(${count}/${MAX_PATHS})</span></h2>
      <form id="add-form" class="add-form">
        <label>From<input name="origin" required maxlength="3" pattern="[A-Za-z]{3}" placeholder="SEA" autocapitalize="characters" /></label>
        <label>To<input name="destination" required maxlength="3" pattern="[A-Za-z]{3}" placeholder="LAX" autocapitalize="characters" /></label>
        <label>Depart<input name="departureDate" type="date" required min="${today}" /></label>
        <label>Return <span class="muted">(optional)</span><input name="returnDate" type="date" min="${today}" /></label>
        <label>Adults<input name="adults" type="number" min="1" max="9" value="1" required /></label>
        <button type="submit" class="primary">Start tracking</button>
      </form>
      <p id="form-error" class="error" hidden></p>
    </section>`;
}

function drawCharts(paths: FlightPath[]): void {
  charts.splice(0).forEach((c) => c.destroy());
  for (const p of paths) {
    const canvas = app.querySelector<HTMLCanvasElement>(`canvas[data-chart="${p.id}"]`);
    if (!canvas) continue;
    charts.push(
      new Chart(canvas, {
        type: 'line',
        data: {
          labels: p.prices.map((s) => fmtDate(s.checkedOn).replace(/, \d{4}$/, '')),
          datasets: [
            {
              data: p.prices.map((s) => s.lowestPrice),
              borderColor: '#1d4ed8',
              backgroundColor: 'rgba(29, 78, 216, 0.1)',
              fill: true,
              tension: 0.25,
              pointRadius: 3,
            },
          ],
        },
        options: {
          responsive: true,
          maintainAspectRatio: false,
          plugins: {
            tooltip: {
              callbacks: {
                label: (ctx) => {
                  const s = p.prices[ctx.dataIndex];
                  return `${money(s.lowestPrice, s.currency)} - ${s.airline}`;
                },
              },
            },
          },
          scales: {
            y: { ticks: { callback: (v) => money(Number(v), p.prices[0]?.currency ?? 'USD') } },
          },
        },
      }),
    );
  }
}

async function renderDashboard(): Promise<void> {
  app.innerHTML = `<p class="muted center">Loading your routes&hellip; (the database may take a moment to wake up)</p>`;
  let paths: FlightPath[];
  try {
    paths = await getPaths(21);
  } catch (e) {
    app.innerHTML = `<section class="card"><p class="error">Couldn't load your routes: ${esc((e as Error).message)}</p><button id="retry" class="primary">Retry</button></section>`;
    document.getElementById('retry')!.addEventListener('click', renderDashboard);
    return;
  }

  app.innerHTML = addForm(paths.length) + paths.map(pathCard).join('');
  drawCharts(paths);

  document.getElementById('add-form')?.addEventListener('submit', async (ev) => {
    ev.preventDefault();
    const form = ev.target as HTMLFormElement;
    const data = new FormData(form);
    const err = document.getElementById('form-error')!;
    const button = form.querySelector('button')!;
    err.hidden = true;
    button.disabled = true;
    button.textContent = 'Checking prices…';
    try {
      await createPath({
        origin: String(data.get('origin')).toUpperCase(),
        destination: String(data.get('destination')).toUpperCase(),
        departureDate: String(data.get('departureDate')),
        returnDate: String(data.get('returnDate') || '') || null,
        adults: Number(data.get('adults')),
      });
      await renderDashboard();
    } catch (e) {
      err.textContent = (e as Error).message;
      err.hidden = false;
      button.disabled = false;
      button.textContent = 'Start tracking';
    }
  });

  app.querySelectorAll<HTMLButtonElement>('button[data-delete]').forEach((btn) =>
    btn.addEventListener('click', async () => {
      if (!confirm('Stop tracking this route and permanently delete all of its price history?')) return;
      btn.disabled = true;
      try {
        await deletePath(Number(btn.dataset.delete));
        await renderDashboard();
      } catch (e) {
        alert((e as Error).message);
        btn.disabled = false;
      }
    }),
  );
}

async function start(): Promise<void> {
  try {
    const account = await initAuth();
    if (!account) return renderSignedOut();
    renderUser(account.name || account.username);
    await renderDashboard();
  } catch (e) {
    app.innerHTML = `<section class="card"><p class="error">${esc((e as Error).message)}</p></section>`;
  }
}

start();
