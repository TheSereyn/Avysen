// What the folder chooser says it is for. A page names one of these purposes; the title is the main process's,
// so a page can't put words of its own in a system dialog.

const folderTitles = {
  backups: 'Choose a folder for backups',
  export: 'Choose a folder to export to',
} as const;

/** The folder chooser's title for a purpose a page gives; anything else is the backups chooser, as it always was. */
export function folderChooserTitle(purpose: unknown): string {
  return purpose === 'export' ? folderTitles.export : folderTitles.backups;
}
