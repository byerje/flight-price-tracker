import { getAccessToken } from './auth';

const baseUrl = (import.meta.env.VITE_API_BASE_URL as string).replace(/\/$/, '');

export interface PriceSnapshot {
  checkedOn: string;
  lowestPrice: number;
  currency: string;
  airline: string;
}

export interface FlightPath {
  id: number;
  origin: string;
  destination: string;
  departureDate: string;
  returnDate: string | null;
  adults: number;
  prices: PriceSnapshot[];
}

export interface NewFlightPath {
  origin: string;
  destination: string;
  departureDate: string;
  returnDate: string | null;
  adults: number;
}

async function request(path: string, init: RequestInit = {}): Promise<Response> {
  const token = await getAccessToken();
  const res = await fetch(`${baseUrl}${path}`, {
    ...init,
    headers: { ...init.headers, Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
  });
  if (!res.ok) {
    const text = await res.text();
    throw new Error(text || `Request failed (${res.status})`);
  }
  return res;
}

export async function getPaths(days = 21): Promise<FlightPath[]> {
  return (await request(`/paths?days=${days}`)).json();
}

export async function createPath(path: NewFlightPath): Promise<void> {
  await request('/paths', { method: 'POST', body: JSON.stringify(path) });
}

export async function deletePath(id: number): Promise<void> {
  await request(`/paths/${id}`, { method: 'DELETE' });
}
