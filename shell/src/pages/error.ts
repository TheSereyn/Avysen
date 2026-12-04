// The error window's buttons, wired to the actions its preload exposes.

interface AvysenShell {
  restart(): void;
  openLogs(): void;
}

const shell = (window as unknown as { avysen: AvysenShell }).avysen;

document.getElementById('restart')?.addEventListener('click', () => shell.restart());
document.getElementById('open-logs')?.addEventListener('click', () => shell.openLogs());
