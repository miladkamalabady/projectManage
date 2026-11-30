type Task = { id: number; status: string; progress?: { nationalId: string; status: string }[] };
export function personalTaskStatus(item: Task, nationalId: string): string {
  return item.status === "cancelled" ? "cancelled" : item.progress?.find(progress => progress.nationalId === nationalId)?.status || item.status;
}
export function orderUserTasks<T extends Task>(items: T[], nationalId: string, submittedIds: number[] = []): T[] {
  const submitted = new Set(submittedIds);
  const rank = (item: T) => submitted.has(item.id) || personalTaskStatus(item, nationalId) === "completed" ? 1 : 0;
  return [...items].sort((left, right) => rank(left) - rank(right));
}
