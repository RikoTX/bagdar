const apiUrl = process.env.NEXT_PUBLIC_API_URL;

if (!apiUrl) {
  throw new Error(
    "NEXT_PUBLIC_API_URL не задан. Скопируйте frontend/.env.example в frontend/.env.local и укажите адрес API.",
  );
}

export const API_URL = apiUrl;

/** Ошибка API в формате ProblemDetails с машинным кодом в поле code (раздел 10 ТЗ). */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | null,
    message: string,
    /** Ошибки по полям для code = validation_failed */
    readonly errors: Record<string, string[]> = {},
  ) {
    super(message);
    this.name = "ApiError";
  }
}

type ProblemDetails = { title?: string; code?: string; errors?: Record<string, string[]> };

async function request<T>(path: string, init: RequestInit): Promise<T> {
  // Сессия — cookie API, поэтому credentials: "include" (пользователь, роль и бизнес берутся из неё)
  const res = await fetch(`${API_URL}${path}`, { ...init, cache: "no-store", credentials: "include" });

  if (!res.ok) {
    const problem = (await res.json().catch(() => null)) as ProblemDetails | null;
    throw new ApiError(
      res.status,
      problem?.code ?? null,
      problem?.title ?? `${res.status} ${res.statusText}`,
      problem?.errors ?? {},
    );
  }

  if (res.status === 204) {
    return undefined as T;
  }

  return res.json() as Promise<T>;
}

export function apiGet<T>(path: string, init?: RequestInit): Promise<T> {
  return request<T>(path, { ...init, method: "GET" });
}

export function apiPost<T>(path: string, body?: unknown, init?: RequestInit): Promise<T> {
  return request<T>(path, {
    ...init,
    method: "POST",
    headers: { "Content-Type": "application/json", ...init?.headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
}

export function apiPut<T>(path: string, body: unknown, init?: RequestInit): Promise<T> {
  return request<T>(path, {
    ...init,
    method: "PUT",
    headers: { "Content-Type": "application/json", ...init?.headers },
    body: JSON.stringify(body),
  });
}

export function apiPatch<T>(path: string, body: unknown, init?: RequestInit): Promise<T> {
  return request<T>(path, {
    ...init,
    method: "PATCH",
    headers: { "Content-Type": "application/json", ...init?.headers },
    body: JSON.stringify(body),
  });
}

export function apiDelete(path: string, init?: RequestInit): Promise<void> {
  return request<void>(path, { ...init, method: "DELETE" });
}

/** Загрузка файла формой multipart/form-data: заголовок Content-Type с границей ставит браузер. */
export function apiUpload<T>(path: string, form: FormData, init?: RequestInit): Promise<T> {
  return request<T>(path, { ...init, method: "POST", body: form });
}
