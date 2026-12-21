package com.wosmanager.transfer;

import android.Manifest;
import android.app.Activity;
import android.content.ContentValues;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.media.MediaScannerConnection;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.MediaStore;
import android.provider.OpenableColumns;
import com.unity3d.player.UnityPlayer;
import org.json.JSONObject;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** Native storage bridge. No database or player-identity logic belongs in this class. */
public final class PlayerTransferActivity extends Activity {
    private static final int PICK_FILE = 4101;
    private static final int STORAGE_PERMISSION = 4102;
    private static final long MAX_BYTES = 16L * 1024L * 1024L; // Match PlayerTransferFormat.MaxFileBytes.
    private boolean completed;
    private boolean working;

    // Called through JNI. Preserve this class/method in proguard-user.txt.
    public static void launch(Activity caller, String receiver, String requestID,
                              boolean importing, String stagedPath, String filename) {
        caller.runOnUiThread(() -> {
            try {
                Intent intent = new Intent(caller, PlayerTransferActivity.class);
                intent.putExtra("receiver", receiver);
                intent.putExtra("requestID", requestID);
                intent.putExtra("importing", importing);
                intent.putExtra("stagedPath", stagedPath);
                intent.putExtra("filename", filename);
                caller.startActivity(intent);
            } catch (Exception ex) { send(receiver, requestID, "error", "Could not open Android file transfer: " + ex.getMessage()); }
        });
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (Build.VERSION.SDK_INT >= 33)
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::handleBack);
        // Never repeat a file write after OS process/activity restoration.
        if (state != null) { complete("error", "File transfer was interrupted. Please try again."); return; }
        try {
            if (getIntent().getBooleanExtra("importing", false)) {
                Intent pick = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                pick.addCategory(Intent.CATEGORY_OPENABLE);
                // Providers sometimes label .txt backups application/octet-stream. Validate contents,
                // not MIME or filename; this also allows renamed files and cloud document providers.
                pick.setType("*/*");
                pick.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                startActivityForResult(pick, PICK_FILE);
            } else if (Build.VERSION.SDK_INT <= 28 &&
                       checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED) {
                requestPermissions(new String[] { Manifest.permission.WRITE_EXTERNAL_STORAGE }, STORAGE_PERMISSION);
            } else { exportFile(); }
        } catch (Exception ex) { complete("error", ex.getMessage()); }
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] grants) {
        super.onRequestPermissionsResult(code, permissions, grants);
        if (code != STORAGE_PERMISSION) return;
        if (grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED) exportFile();
        else complete("error", "Storage permission is required to save to Downloads on Android 8/9. No backup was saved.");
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != PICK_FILE || completed) return;
        if (resultCode != RESULT_OK || data == null || data.getData() == null) {
            complete("cancel", "No file selected."); return;
        }
        Uri uri = data.getData();
        working = true;
        new Thread(() -> {
            File target = new File(getIntent().getStringExtra("stagedPath"));
            try (InputStream input = getContentResolver().openInputStream(uri);
                 FileOutputStream output = new FileOutputStream(target)) {
                if (input == null) throw new IOException("The selected file could not be opened.");
                copy(input, output);
                output.getFD().sync();
            } catch (Exception ex) {
                target.delete();
                complete("error", "Could not read the selected file: " + ex.getMessage());
                return;
            }
            complete("ok", "File ready to import.");
        }, "WOS-import-file").start();
    }

    private void exportFile() {
        if (working || completed) return;
        working = true;
        new Thread(() -> {
            try {
                File source = new File(getIntent().getStringExtra("stagedPath"));
                String filename = getIntent().getStringExtra("filename");
                String saved = Build.VERSION.SDK_INT >= 29
                    ? exportToMediaStore(source, filename) : exportLegacy(source, filename);
                complete("ok", "Downloads/" + saved);
            } catch (Exception ex) { complete("error", "Could not save the backup to Downloads: " + ex.getMessage()); }
        }, "WOS-export-file").start();
    }

    private String exportToMediaStore(File source, String filename) throws IOException {
        ContentValues values = new ContentValues();
        values.put(MediaStore.Downloads.DISPLAY_NAME, filename);
        values.put(MediaStore.Downloads.MIME_TYPE, "text/plain");
        values.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS);
        values.put(MediaStore.Downloads.IS_PENDING, 1);
        Uri uri = getContentResolver().insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
        if (uri == null) throw new IOException("Android could not create the file.");
        try {
            try (InputStream input = new FileInputStream(source);
                 OutputStream output = getContentResolver().openOutputStream(uri, "w")) {
                if (output == null) throw new IOException("Android could not write the file.");
                copy(input, output);
            }
            values.clear();
            values.put(MediaStore.Downloads.IS_PENDING, 0);
            if (getContentResolver().update(uri, values, null, null) != 1)
                throw new IOException("Android could not publish the completed backup.");
            try (Cursor cursor = getContentResolver().query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null)) {
                if (cursor != null && cursor.moveToFirst()) filename = cursor.getString(0);
            }
            return filename;
        } catch (Exception ex) {
            // Do not leave a visible partial backup on failure.
            try { getContentResolver().delete(uri, null, null); } catch (Exception ignored) { }
            if (ex instanceof IOException) throw (IOException) ex;
            throw new IOException(ex);
        }
    }

    @SuppressWarnings("deprecation")
    private String exportLegacy(File source, String filename) throws IOException {
        File downloads = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS);
        if (!downloads.isDirectory() && !downloads.mkdirs()) throw new IOException("Downloads is unavailable.");
        File target = new File(downloads, filename);
        if (!target.createNewFile()) throw new IOException("This backup filename already exists. Please export again.");
        try (InputStream input = new FileInputStream(source); FileOutputStream output = new FileOutputStream(target)) {
            copy(input, output);
            output.getFD().sync();
        } catch (IOException ex) { target.delete(); throw ex; }
        MediaScannerConnection.scanFile(this, new String[] { target.getAbsolutePath() }, new String[] { "text/plain" }, null);
        return target.getName();
    }

    private static void copy(InputStream input, OutputStream output) throws IOException {
        byte[] buffer = new byte[16384];
        long total = 0;
        int count;
        while ((count = input.read(buffer)) != -1) {
            total += count;
            if (total > MAX_BYTES) throw new IOException("The file exceeds the 16 MB limit.");
            output.write(buffer, 0, count);
        }
        output.flush();
    }

    private void complete(String status, String message) {
        runOnUiThread(() -> {
            if (completed) return;
            completed = true;
            send(getIntent().getStringExtra("receiver"), getIntent().getStringExtra("requestID"), status, message);
            finish();
        });
    }

    private static void send(String receiver, String requestID, String status, String message) {
        try {
            JSONObject result = new JSONObject();
            result.put("requestID", requestID);
            result.put("status", status);
            result.put("message", message);
            UnityPlayer.UnitySendMessage(receiver, "OnNativeResult", result.toString());
        } catch (Exception ex) { android.util.Log.e("WOS-Transfer", "Could not report file transfer result", ex); }
    }

    @SuppressWarnings("deprecation") // Android 8-12 fallback; newer devices use the dispatcher above.
    @Override public void onBackPressed() { handleBack(); }

    private void handleBack() {
        if (!working) complete("cancel", "Cancelled.");
    }
}
