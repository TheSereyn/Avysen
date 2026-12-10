import assert from 'node:assert/strict';
import { test } from 'node:test';
import { folderChooserTitle } from './choosers.ts';

test('the folder chooser says what it is for, and only in its own words', () => {
  assert.equal(folderChooserTitle('export'), 'Choose a folder to export to');
  assert.equal(folderChooserTitle('backups'), 'Choose a folder for backups');
  assert.equal(folderChooserTitle(undefined), 'Choose a folder for backups');
  assert.equal(folderChooserTitle('Enter your password'), 'Choose a folder for backups');
  assert.equal(folderChooserTitle({ toString: () => 'export' }), 'Choose a folder for backups');
});
