const salesLines = document.getElementById("sales-lines");
function updateButtons() {
    for (const button of salesLines.querySelectorAll("[data-remove]")) button.disabled = salesLines.children.length === 1;
}
document.getElementById("add-sales-line").addEventListener("click", () => {
    const row = salesLines.firstElementChild.cloneNode(true);
    row.querySelector("select").value = "";
    row.querySelector("[name=Quantities]").value = 1;
    row.querySelector("[name=Prices]").value = "";
    salesLines.append(row);
    updateButtons();
    row.querySelector("select").focus();
});
salesLines.addEventListener("click", event => {
    if (event.target.matches("[data-remove]") && salesLines.children.length > 1) {
        event.target.closest(".sales-row").remove();
        updateButtons();
    }
});
updateButtons();
