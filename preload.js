const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('lyra', {
  pickApp: () => ipcRenderer.invoke('lyra:pick-app')
});
