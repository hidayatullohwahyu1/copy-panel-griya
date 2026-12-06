# Copy Panel — Canon iR-ADV 4235 (Griya Copy)

Aplikasi Windows untuk operator mesin fotokopi: hasil **Scan to Folder** dari mesin muncul otomatis, disusun
(Job Build), dipratinjau, lalu dicetak ke iR-ADV 4235 dengan pengaturan rangkap, kertas, dan bolak-balik — dengan tombol besar.

Alur: `Mesin: Scan to Folder (SMB)` → `hot folder di PC` → `Copy Panel` → `driver Canon Generic Plus UFR II` → `mesin mencetak`.

## Fase 1 (selesai)
- **Hot folder**: scan PDF/JPG/PNG/TIFF muncul ≤ 5 detik (terukur ±1 dtk); file yang masih ditulis ditunggu sampai selesai.
- **Pengenalan ukuran**: A3, A4, A5, A6, B4, B5, F4/FLSC, Letter, Legal, KTP — tampil di daftar & pratinjau;
  kertas cetak dipilih otomatis mengikuti ukuran asli saat Job masih kosong (seperti *Auto Paper* di mesin).
- **Job Build**: gabung beberapa scan, seret untuk mengurutkan, putar 90°, hapus halaman.
- **Pratinjau** = hasil cetak (gambar yang sama dipakai untuk cetak).
- **Cetak**: rangkap, collate, A4 / F4 (memakai entri *Foolscap/Folio* driver Canon) / A5 / A3 / Letter / Legal,
  1 sisi / 2 sisi tepi panjang / tepi pendek, hitam putih / warna, skala Otomatis / 100% / Pas kertas, putar otomatis.
- **Print & Check**: cetak 1 rangkap dulu, sisanya setelah dicek.
- Cek status printer (offline, kertas habis/macet, pintu terbuka) dengan pesan Bahasa Indonesia.
- Anti-crash: semua error ditangkap dan dicatat ke `%LOCALAPPDATA%\CopyPanel\logs`, hanya satu jendela aplikasi.

## Fase 2 (selesai)
- **Sumber kertas**: Otomatis / Laci 1 / Laci 2 / Laci 3 / Laci 4 / Baki manual (bypass), ditulis ke `psk:PageInputBin`
  (driver Canon: `ns0000:Cassette1..4`, `psk:Manual`). Pilihan terakhir diingat.
- **Copy ID Card**: scan depan lalu belakang (kartu boleh di mana saja / miring di kaca). Kartu dicari otomatis,
  diluruskan, dan dicetak **ukuran asli 85,6 × 54 mm**: depan di setengah atas, belakang di setengah bawah, 1 lembar.
- **N on 1**: 2 / 4 / 8 halaman per sisi (urutan baca kiri→kanan, atas→bawah; 2 & 8 halaman diputar seperti mesin).
- **Olah gambar**: Jenis original (Teks + Foto / Teks / Foto), Kepekatan −4..+4, Ketajaman −3..+3; pratinjau ikut berubah.
- **Beda ukuran original**: skala Otomatis per halaman (ukuran asli bila muat, diperkecil bila tidak).

## Fase 3 (selesai)
- **Booklet**: halaman disusun 2 per sisi dan otomatis bolak-balik tepi pendek; tumpuk, lipat di tengah → buku
  (A4 jadi A5). Halaman kosong ditambah di akhir sampai kelipatan 4 (10 halaman → 12, 3 lembar).
- **Buku → 2 hal** (Book → 2 Pages): scan buku terbuka (mendatar) dipotong jadi halaman kiri & kanan, dicetak ukuran asli.
- **Ulang gambar** (Repeat Images): 2×2, 3×3, atau otomatis (ukuran asli sebanyak muat, mis. KTP 10× di A4, jarak 3 mm).
- **Hapus tepi** (Erase Frame) atas/bawah/kiri/kanan, **margin jilid** (Gutter) kiri/atas — di sisi belakang
  bolak-balik pindah ke seberang, **geser isi** (Shift), **cermin** (Mirror), **negatif** (Nega/Posi).

## Persiapan di mesin (sekali)
1. Di PC: buat folder `C:\ScanIn` → Copy Panel → ⚙ Pengaturan → **Bagikan folder ini di jaringan** (izin Administrator).
2. Di mesin: Address Book → tambah tujuan **File**, protokol Windows (SMB), alamat `\NAMA-PC\ScanIn`, akun Windows PC.
3. Format scan: PDF (atau JPEG/TIFF), 300 dpi. Lalu scan → Start: hasil langsung muncul di Copy Panel.

## Pintasan
`Ctrl+P` cetak · `Ctrl+Shift+P` cetak 1 dulu · `Ctrl+O` buka file · `PageUp/PageDown` pindah halaman ·
`Del`/`R` di daftar halaman = hapus/putar · `F5` muat ulang printer. (F1–F8 disiapkan untuk preset di Fase 5.)

## Pengembangan
- .NET 10 · WPF + CommunityToolkit.Mvvm · Microsoft.Extensions.Hosting · PDFtoImage (PDFium, MIT) · xUnit.
- `src/CopyPanel.Core` logika murni (ukuran dalam **mm**), `src/CopyPanel.App` tampilan & cetak, `tests/` unit test.
- Uji: `dotnet test` · uji tanpa mencetak (hot folder, XPS, validasi PrintTicket ke driver Canon): `CopyPanel.exe --selftest <folder>`.
- Paket: `powershell -ExecutionPolicy Bypass -File publish.ps1` → `publish\CopyPanel-x64\CopyPanel.exe` + shortcut Desktop.

### Catatan driver Canon Generic Plus UFR II
Bolak-balik ada di fitur `psk:DocumentDuplex` (bukan tingkat job), dan bawaan Windows untuk antrean ini
bisa bolak-balik. Copy Panel **selalu** menulis pilihan sisi secara tegas ke PrintTicket (lihat `PrintSchema`).

## Fase berikutnya (PRD)
4 Stempel & finishing · 5 Preset, log, arsip.
