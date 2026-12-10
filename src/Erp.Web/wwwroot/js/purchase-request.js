const lines = document.getElementById("request-lines");
function updateRemoveButtons() {
    for (const button of lines.querySelectorAll("[data-remove]")) {
        button.disabled = lines.children.length === 1;
    }
}
document.getElementById("add-line").addEventListener("click", () => {
    const row = lines.firstElementChild.cloneNode(true);
    row.querySelector("select").value = "";
    row.querySelector("input").value = 1;
    lines.append(row);
    updateRemoveButtons();
    row.querySelector("select").focus();
});
lines.addEventListener("click", event => {
    if (event.target.matches("[data-remove]") && lines.children.length > 1) {
        event.target.closest(".request-row").remove();
        updateRemoveButtons();
    }
});
updateRemoveButtons();
