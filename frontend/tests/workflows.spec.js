import { expect, test } from '@playwright/test';

const fixturePassword = 'Browser-fixture-only-9!';

async function signIn(page, email) {
  await page.goto('/');
  await page.getByLabel('Email address').fill(email);
  await page.getByLabel('Password').fill(fixturePassword);
  await page.getByRole('button', { name: 'Sign in' }).click();
}

function localDate(days, hour) {
  const value = new Date();
  value.setDate(value.getDate() + days);
  value.setHours(hour, 0, 0, 0);
  return new Date(value.valueOf() - value.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

test('organizer publishes and approves a checklist, then attendee reserves and cancels', async ({ page, browser, baseURL }) => {
  const title = 'Browser test workshop';
  await signIn(page, 'organizer@example.test');
  await page.getByRole('link', { name: 'New event' }).click();
  await page.getByLabel('Event title').fill(title);
  await page.getByLabel('Description').fill('Design a campus sensor with the robotics club.');
  await page.getByLabel('Location').fill('Maker Lab');
  await page.getByLabel('Starts').fill(localDate(3, 11));
  await page.getByLabel('Ends').fill(localDate(3, 10));
  await page.getByLabel('Capacity', { exact: true }).fill('1');
  await page.getByRole('button', { name: 'Save draft' }).click();
  await expect(page.getByText('End time must be later than start time.')).toBeVisible();
  await expect(page.getByLabel('Event title')).toHaveValue(title);
  await page.getByLabel('Ends').fill(localDate(3, 12));
  await page.getByRole('button', { name: 'Save draft' }).click();
  await page.getByRole('button', { name: 'Publish event' }).click();
  await expect(page.getByText('Event published. Attendees can now reserve a seat.')).toBeVisible();

  // Keep the AI suggestions deterministic while all approval and event writes use the actual backend.
  await page.route(/\/api\/v1\/events\/\d+\/checklist\/draft$/, (route) => route.fulfill({
    json: { success: true, data: { items: [{ text: 'Get sensor kits', dueAtUtc: null }] } },
  }));
  await page.route(/\/api\/v1\/events\/\d+\/checklist\/revise$/, (route) => route.fulfill({
    json: { success: true, data: { items: [{ text: 'Prepare two sensor kits', dueAtUtc: null }] } },
  }));
  await page.getByRole('button', { name: 'Generate draft' }).click();
  await expect(page.getByRole('region', { name: 'AI suggestions' })).toContainText('Get sensor kits');
  await page.getByRole('button', { name: 'Use suggestions' }).click();
  await page.getByLabel('Revision instruction').fill('Adapt the checklist for a two-person team');
  await page.getByRole('button', { name: 'Revise with AI' }).click();
  await expect(page.getByRole('region', { name: 'AI suggestions' })).toContainText('Prepare two sensor kits');
  await page.getByRole('button', { name: 'Use suggestions' }).click();
  await page.getByRole('button', { name: 'Approve and save' }).click();
  await expect(page.getByText('Approved checklist saved.')).toBeVisible();
  await page.reload();
  await expect(page.getByLabel('Task 1', { exact: true })).toHaveValue('Prepare two sensor kits');

  const attendee = await browser.newContext({ baseURL });
  try {
    const guest = await attendee.newPage();
    await signIn(guest, 'attendee2@example.test');
    await guest.getByRole('link', { name: `View ${title}` }).click();
    await guest.getByRole('button', { name: 'Reserve a seat' }).click();
    await expect(guest.getByText('Your seat is reserved.')).toBeVisible();
    await guest.getByRole('navigation', { name: 'Main navigation' }).getByRole('link', { name: 'My registrations' }).click();
    await guest.getByRole('button', { name: 'Cancel registration' }).click();
    await guest.getByRole('button', { name: 'Confirm cancellation' }).click();
    await expect(guest.getByText('Cancelled', { exact: true })).toBeVisible();
    await guest.getByRole('link', { name: 'Browse events' }).click();
    await guest.getByRole('link', { name: `View ${title}` }).click();
    await expect(guest.getByText('1 seat available')).toBeVisible();
    await guest.getByRole('link', { name: 'Back to events' }).click();
    await guest.getByRole('link', { name: 'View Hands-on Robotics Lab' }).click();
    await guest.getByRole('button', { name: 'Reserve a seat' }).click();
    await expect(guest.getByRole('alert')).toContainText('This event has no seats left.');
  } finally {
    await attendee.close();
  }
});

test('mobile organizer keeps manual edits when the live provider is unavailable', async ({ page }, testInfo) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await signIn(page, 'organizer@example.test');
  await expect(page.getByRole('heading', { name: 'My events' })).toBeVisible();
  await page.screenshot({ path: testInfo.outputPath('mobile-events.png'), fullPage: true });
  await page.getByRole('link', { name: 'Manage Campus API Design Workshop' }).click();
  await page.getByRole('button', { name: 'Add task' }).click();
  await page.getByLabel('Task 1', { exact: true }).fill('Confirm the room booking');
  await page.getByRole('button', { name: 'Generate draft' }).click();
  await expect(page.getByRole('alert')).toContainText('temporarily unavailable');
  await expect(page.getByLabel('Task 1', { exact: true })).toHaveValue('Confirm the room booking');
  await page.getByRole('button', { name: 'Approve and save' }).click();
  await expect(page.getByText('Approved checklist saved.')).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in to ClubFlow' })).toBeVisible();
});
