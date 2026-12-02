/** Ответ /api/v1/auth/login, /auth/register и /me. Заменится типом из OpenAPI (ARCH-07). */
export type MeResponse = {
  userId: string;
  name: string;
  email: string;
  businessId: string;
  businessName: string;
  role: "owner" | "marketer" | "seller";
};
