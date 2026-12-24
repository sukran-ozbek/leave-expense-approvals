import { ExpenseCategory, ExpensePolicy } from './models';

export interface DraftItem {
  date: Date | null;
  category: ExpenseCategory;
  amount: number | null;
  description: string;
  receiptId: string | null;
  receiptName: string | null;
  uploading: boolean;
}

/** The same rules the API applies, shown while the claim is being filled in. The API stays the judge. */
export function itemHints(
  item: DraftItem,
  policy: ExpensePolicy | null,
): { needsReceipt: boolean; overLimitBy: number | null } {
  if (!policy || item.amount === null) {
    return { needsReceipt: false, overLimitBy: null };
  }
  const limit = policy.categoryLimits[item.category];
  return {
    needsReceipt: item.amount > policy.receiptRequiredAbove && !item.receiptId,
    overLimitBy:
      limit !== undefined && item.amount > limit
        ? Math.round((item.amount - limit) * 100) / 100
        : null,
  };
}

export function draftTotal(items: DraftItem[]): number {
  return Math.round(items.reduce((sum, i) => sum + (i.amount ?? 0), 0) * 100) / 100;
}

export function draftProblems(
  title: string,
  items: DraftItem[],
  policy: ExpensePolicy | null,
): string[] {
  const problems: string[] = [];
  if (!title.trim()) {
    problems.push('Give the claim a short title.');
  }
  items.forEach((item, i) => {
    const n = i + 1;
    if (!item.date) problems.push(`Item ${n}: pick the date.`);
    if (!item.amount || item.amount <= 0) problems.push(`Item ${n}: enter the amount.`);
    if (!item.description.trim()) problems.push(`Item ${n}: say what it was.`);
    if (itemHints(item, policy).needsReceipt) problems.push(`Item ${n}: attach the receipt.`);
  });
  return problems;
}
