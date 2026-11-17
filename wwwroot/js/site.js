// SepetMarket - Global Para / Tutar Biçimlendirme & Ayrıştırma Yardımcıları
// Türkçe (virgül ",") ve uluslararası (nokta ".") ayraçlarını hatasız destekler

/**
 * Kullanıcı girdisinden veya metinden ondalık sayıyı nokta (.) ya da virgül (,) fark etmeksizin
 * güvenli bir float sayıya dönüştürür.
 * @param {string|number} val
 * @returns {number}
 */
window.parseFlexibleMoney = function (val) {
    if (val === null || val === undefined) return 0;
    if (typeof val === 'number') return isNaN(val) ? 0 : val;
    var s = String(val).trim().replace(/[^0-9.,-]/g, '');
    if (!s) return 0;

    // Hem nokta hem virgül varsa (örn. 1.250,50 veya 1,250.50)
    if (s.indexOf('.') !== -1 && s.indexOf(',') !== -1) {
        if (s.indexOf('.') < s.indexOf(',')) {
            s = s.replace(/\./g, '').replace(',', '.');
        } else {
            s = s.replace(/,/g, '');
        }
    } else if (s.indexOf(',') !== -1) {
        // Sadece virgül varsa (örn. 150,50) noktaya çevir
        s = s.replace(',', '.');
    }

    var num = parseFloat(s);
    return isNaN(num) ? 0 : num;
};

/**
 * Sayıyı Türkiye para formatında (1.250,50) biçimlendirir.
 * @param {number|string} val
 * @returns {string}
 */
window.formatMoney = function (val) {
    var num = typeof val === 'number' ? val : window.parseFlexibleMoney(val);
    return num.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
};
