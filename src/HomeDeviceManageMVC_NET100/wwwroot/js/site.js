// 依下拉選單的值顯示 / 隱藏區塊。
// 用法：<select data-toggles="#目標" data-show-when="值">，選到該值時顯示目標，否則隱藏。
// 例：設備表單的「Home Assistant 實體」只在資料來源為 Home Assistant 時出現。
document.querySelectorAll('select[data-toggles]').forEach(select => {
    const target = document.querySelector(select.dataset.toggles);
    if (!target) return;

    const update = () => { target.hidden = select.value !== select.dataset.showWhen; };
    select.addEventListener('change', update);
    update();
});
