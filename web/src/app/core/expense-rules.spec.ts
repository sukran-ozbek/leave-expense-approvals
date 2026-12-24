import { DraftItem, draftProblems, draftTotal, itemHints } from './expense-rules';
import { ExpensePolicy } from './models';

const policy: ExpensePolicy = {
  currency: 'EUR',
  financeApprovalThreshold: 500,
  receiptRequiredAbove: 25,
  categoryLimits: { Meals: 60, Accommodation: 180 },
  maxAgeDays: 90,
};

const item = (over: Partial<DraftItem> = {}): DraftItem => ({
  date: new Date(2026, 11, 1),
  category: 'Meals',
  amount: 20,
  description: 'Lunch',
  receiptId: null,
  receiptName: null,
  uploading: false,
  ...over,
});

describe('expense rules', () => {
  it('asks for a receipt above the limit', () => {
    expect(itemHints(item({ amount: 25 }), policy).needsReceipt).toBe(false);
    expect(itemHints(item({ amount: 25.01 }), policy).needsReceipt).toBe(true);
    expect(itemHints(item({ amount: 80, receiptId: 'r1' }), policy).needsReceipt).toBe(false);
  });

  it('shows how far over the category limit an item is', () => {
    expect(itemHints(item({ amount: 72.5, receiptId: 'r' }), policy).overLimitBy).toBe(12.5);
    expect(
      itemHints(item({ category: 'Travel', amount: 900, receiptId: 'r' }), policy).overLimitBy,
    ).toBeNull();
  });

  it('adds up without floating point noise', () => {
    expect(draftTotal([item({ amount: 0.1 }), item({ amount: 0.2 })])).toBe(0.3);
  });

  it('lists what is missing before sending', () => {
    const problems = draftProblems(
      '',
      [item({ amount: null, description: ' ' }), item({ amount: 40 })],
      policy,
    );
    expect(problems).toEqual([
      'Give the claim a short title.',
      'Item 1: enter the amount.',
      'Item 1: say what it was.',
      'Item 2: attach the receipt.',
    ]);
  });
});
