(function () {
    function computePhilippineGrade(avg) {
        if (avg >= 97.00) return { code: "1.00", remarks: "Passed" };
        if (avg >= 94.00) return { code: "1.25", remarks: "Passed" };
        if (avg >= 91.00) return { code: "1.50", remarks: "Passed" };
        if (avg >= 88.00) return { code: "1.75", remarks: "Passed" };
        if (avg >= 85.00) return { code: "2.00", remarks: "Passed" };
        if (avg >= 82.00) return { code: "2.25", remarks: "Passed" };
        if (avg >= 79.00) return { code: "2.50", remarks: "Passed" };
        if (avg >= 76.00) return { code: "2.75", remarks: "Passed" };
        if (avg >= 75.00) return { code: "3.00", remarks: "Passed" };
        return { code: "5.00", remarks: "Failed" };
    }

    function mapCodeToRemarks(code) {
        if (code === "INC") return "Incomplete";
        if (code === "DRP") return "Dropped";
        if (code === "W") return "Withdrawn";
        if (code === "5.00") return "Failed";
        if (code !== "") return "Passed";
        return "In Progress";
    }

    function syncRemarksUI(badge, hiddenInput, remarks) {
        hiddenInput.value = remarks;
        badge.textContent = remarks;
        badge.className = "badge js-remarks-badge " + (
            remarks === "Passed" ? "bg-success-subtle text-success border border-success-subtle" :
            remarks === "Failed" ? "bg-danger-subtle text-danger border border-danger-subtle" :
            (remarks === "Incomplete" || remarks === "Dropped" || remarks === "Withdrawn")
                ? "bg-warning-subtle text-dark border border-warning-subtle" :
            "bg-light text-dark border"
        );
    }

    document.querySelectorAll("tr[data-grade-row]").forEach(function (row) {
        const midInput = row.querySelector(".js-midterm");
        const finInput = row.querySelector(".js-final");
        const compCell = row.querySelector(".js-computed");
        const codeSelect = row.querySelector(".js-grade-code");
        const remHidden = row.querySelector(".js-remarks-hidden");
        const remBadge = row.querySelector(".js-remarks-badge");

        function updateFromScores() {
            const midVal = parseFloat(midInput.value);
            const finVal = parseFloat(finInput.value);

            if (!isNaN(midVal) && !isNaN(finVal)) {
                const avg = Math.round(((midVal + finVal) / 2) * 100) / 100;
                compCell.textContent = avg.toFixed(2) + "%";

                if (!["INC", "DRP", "W"].includes(codeSelect.value)) {
                    const res = computePhilippineGrade(avg);
                    codeSelect.value = res.code;
                    syncRemarksUI(remBadge, remHidden, res.remarks);
                }
            } else {
                compCell.textContent = "—";
            }
        }

        codeSelect.addEventListener("change", function () {
            syncRemarksUI(remBadge, remHidden, mapCodeToRemarks(codeSelect.value));
        });

        midInput.addEventListener("input", updateFromScores);
        finInput.addEventListener("input", updateFromScores);

        if (codeSelect.value) {
            codeSelect.dispatchEvent(new Event("change"));
        } else {
            updateFromScores();
        }
    });
})();