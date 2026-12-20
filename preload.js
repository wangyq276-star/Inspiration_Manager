// 预加载脚本：通过 contextBridge 向界面暴露最小 API
const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('api', {
  loadData: () => ipcRenderer.invoke('data:load'),
  saveItem: (item) => ipcRenderer.invoke('data:saveItem', item),
  updateMany: (ids, changes) => ipcRenderer.invoke('data:updateMany', { ids, changes }),
  trashItem: (id) => ipcRenderer.invoke('data:trashItem', id),
  restoreItem: (id) => ipcRenderer.invoke('data:restoreItem', id),
  purgeItem: (id) => ipcRenderer.invoke('data:purgeItem', id),
  exportData: () => ipcRenderer.invoke('data:export'),
  listBackups: () => ipcRenderer.invoke('backups:list'),
  restoreBackup: (name) => ipcRenderer.invoke('backups:restore', name),
  openDataFolder: () => ipcRenderer.invoke('app:openDataFolder'),
  onRequestClose: (callback) => ipcRenderer.on('app:requestClose', () => callback()),
  confirmClose: () => ipcRenderer.send('app:confirmClose')
});
