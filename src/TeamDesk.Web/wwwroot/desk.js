// Native dialogs supply the focus trap and restore focus to the triggering control.
window.teamDesk = {
  showDialog(element) {
    if (!element.open) element.showModal();
  },
  async saveCsv(filename, reference) {
    const content = await reference.arrayBuffer();
    const url = URL.createObjectURL(new Blob([content], {type: "text/csv;charset=utf-8"}));
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 30000);
  }
};
