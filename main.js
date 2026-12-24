const { app, BrowserWindow, dialog, ipcMain } = require('electron');
const path = require('path');

const createWindow = () => {
  const win = new BrowserWindow({
    width: 1440,
    height: 920,
    minWidth: 1120,
    minHeight: 720,
    backgroundColor: '#030504',
    titleBarStyle: 'hiddenInset',
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      preload: path.join(__dirname, 'preload.js')
    }
  });

  win.loadFile(path.join(__dirname, 'index.html'));
};

app.whenReady().then(() => {
  ipcMain.handle('lyra:pick-app', async () => {
    const result = await dialog.showOpenDialog({
      title: '选择要放入 Lyra Dock 的应用',
      properties: ['openFile'],
      filters: process.platform === 'win32' ? [{ name: '应用程序', extensions: ['exe', 'lnk'] }] : undefined
    });
    if (result.canceled || !result.filePaths[0]) return null;
    const selectedPath = result.filePaths[0];
    return { name: path.basename(selectedPath, path.extname(selectedPath)), path: selectedPath };
  });
  createWindow();
  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow();
  });
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit();
});
