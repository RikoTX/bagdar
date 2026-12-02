import { Text } from "@/components/ui";

/** Ошибки формы: каждая строкой, цветом danger. */
export function FormErrors({ messages }: { messages: string[] }) {
  if (messages.length === 0) return null;
  return (
    <div role="alert" className="flex flex-col gap-4">
      {messages.map((m) => (
        <Text key={m} variant="small" tone="danger">
          {m}
        </Text>
      ))}
    </div>
  );
}
