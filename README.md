# Glance

**Sekilas aja, semuanya kelihatan.**

Jam berapa di Tokyo? Sore nanti perlu bawa payung? Baterai earbuds masih cukup buat perjalanan pulang?

Glance menaruh jawabannya di desktop Windows. Pilih widget yang kamu butuhkan, geser ke tempat yang pas, lalu lanjutkan harimu.

## Empat widget. Sesuka kamu.

### Baterai · Masih cukup buat satu lagu lagi?

Lihat daya laptop dan perangkat Bluetooth dalam satu tempat. Pilih lingkaran kecil, deretan persentase, atau daftar lengkap dengan nama perangkat. Arahkan kursor ke lingkaran untuk melihat detailnya.

Di 20–40%, lingkaran berubah kuning. Di bawah 20%, merah. Begitu kamu colok charger, hijau lagi. Estimasi waktu mengikuti pemakaian. Kalau muncul tanda strip, Windows atau perangkatmu belum memberikan angka baterai.

### Kalender · Hari ini mau ngapain?

Pilih tampilan tanggal, agenda, kalender bulanan, atau gabungkan jadwal dan kalender dalam satu kartu. Klik tanggal, tekan **+**, lalu masukkan tugas dan waktunya. Belum tahu jamnya? Pilih **Sepanjang hari**.

Klik lingkaran untuk menandai tugas selesai. Klik judulnya untuk mengedit, memindahkan jadwal, atau menghapusnya. Pilih **Hari ini** untuk kembali ke tanggal sekarang.

### Cuaca · Sebelum melangkah keluar

Klik kanan → **Pilih kota…**, lalu ketik minimal dua huruf. Kalender dan Cuaca memakai kota yang sama. Latar ikut berubah mengikuti waktu dan cuaca di sana.

Lihat angin dan peluang hujan tertinggi dalam enam jam ke depan, cek waktu matahari terbit atau terbenam, atau buka prakiraan per jam dan lima hari. Suhu dalam °C, angin dalam km/jam, waktu mengikuti kota pilihanmu.

Cuaca diperbarui tiap 15 menit. Kalau koneksi putus, Glance menampilkan data terakhir yang usianya maksimal 24 jam, lengkap dengan label **Cache** dan waktu pembaruan. Glance mencoba lagi 10 menit kemudian.

### Jam · Satu meja, empat zona waktu

Pilih analog klasik, analog minimalis, digital, atau empat jam dunia dalam kotak maupun satu baris. Klik kanan → **Kota jam** untuk mengganti kota. Format 12/24 jam dan jarum detik bisa kamu atur di **Pengaturan**. Kota yang sudah disimpan tetap bisa dipakai saat offline.

Butuh pengingat? Buka **Alarm dan timer…** lewat Jam atau ikon Glance. Alarm mengikuti waktu lokal Windows. Timer bisa dijeda dan dilanjutkan. Menyembunyikan Jam tetap membiarkan keduanya aktif. Glance tidak membangunkan PC. Pengingat yang terlewat muncul saat PC aktif atau Glance dibuka lagi.

## Bikin desktop terasa pas

1. Klik kanan widget atau ikon Glance di area notifikasi Windows. Buka **Pilih widget**.
2. Pilih **Atur widget**. Geser kartu dan ikuti garis biru untuk melihat posisi akhirnya. Saat dilepas, kartu merapat ke grid atau kartu di dekatnya dengan jarak 12 piksel logis.
3. Tarik pojok kanan bawah Baterai, Cuaca, atau Jam untuk berganti ukuran. Cuaca dan Jam mengingat tampilan kecil terakhir. Untuk Kalender, pilih tampilan lewat klik kanan.
4. Tekan **−** untuk menyembunyikan kartu tanpa menghapus datanya. Klik **Selesai** untuk mengunci kembali posisi yang sebelumnya dikunci.

Di **Pengaturan**, kamu bisa mengikuti tema Windows, mengatur transparansi tiap widget dari 0–70%, dan menyalakan Glance saat masuk Windows.

Semua widget tersembunyi? Buka **Pilih widget** dari ikon Glance di area notifikasi. Klik kiri ikon untuk menampilkan atau menyembunyikan Baterai. Pintasannya **Ctrl + Alt + Shift + B** kalau tersedia.

## Jalankan di Windows

Glance dibuat dengan C# dan WPF. Siapkan Windows 10 versi 2004 atau lebih baru dan .NET 10 SDK. Efek kaca buram dengan sudut membulat tersedia di Windows 11 yang mendukungnya. Konfigurasi lain memakai latar transparan.

Buka PowerShell di folder proyek, lalu jalankan

```powershell
dotnet run
```

Glance hanya berjalan satu kali per sesi Windows. Sebelum menjalankan build baru, klik kanan ikon Glance → **Keluar dari Glance**. Untuk langsung membuka Jam atau Kalender, gunakan `dotnet run -- --add-clock` atau `dotnet run -- --add-calendar`.

## Yang tersimpan di PC kamu

Pengaturan (`settings.json`), tugas (`agenda.json`), dan cache cuaca (`weather.json`) ada di `%LOCALAPPDATA%\BatteryWidget`. Tugas tidak disinkronkan ke kalender lain dan tetap ada saat pengaturan direset. Mengganti atau menghapus kota cuaca akan membersihkan cache.

Pencarian kota mengirim teks pencarian ke [Open-Meteo Geocoding](https://open-meteo.com/en/docs/geocoding-api). Kalender dan Cuaca menggunakan koordinat kota pilihanmu untuk mengambil prakiraan dari [Open-Meteo](https://open-meteo.com/).

Glance memakai SF Pro Text dan SF Pro Display kalau sudah terpasang. Alternatifnya, [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1) sudah disertakan dengan [lisensi SIL Open Font](Fonts/LICENSE.txt). Buka ulang Glance setelah mengganti font sistem.

## Buat yang suka ngulik

Jalankan pengujian dengan layar aktif dan widget terlihat. Skrip membuka empat widget sementara dengan pengaturan terpisah, lalu menutupnya setelah selesai.

```powershell
.\tools\Measure-Glance.ps1 -Regression -Seconds 100 -Cycles 40
```

Lihat hasil tes, contoh render, dan `metrics.csv` di `bin\Perf-*\bin\Run`. Untuk mengukur kondisi diam selama satu jam, gunakan `-Seconds 3600 -Cycles 0`. Untuk memantau proses yang sedang berjalan, gunakan `.\tools\Watch-GlanceMemory.ps1 -ProcessId <PID> -Minutes 120` dan ganti `<PID>` dengan ID proses Glance.

Baca [catatan performa](PERFORMANCE.md) untuk hasil pengukuran dan batasan tes.
