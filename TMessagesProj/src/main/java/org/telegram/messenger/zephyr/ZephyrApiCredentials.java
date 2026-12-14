package org.telegram.messenger.zephyr;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;
import org.telegram.messenger.BuildVars;
import java.io.File;
import java.io.FileOutputStream;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

public final class ZephyrApiCredentials {
    private static final String ALIAS = "zephyr.telegram.api.v1";

    private static AtomicFile file(Context context) {
        return new AtomicFile(new File(context.getNoBackupFilesDir(), ALIAS));
    }

    private static SecretKey key(boolean create) throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        SecretKey existing = (SecretKey) store.getKey(ALIAS, null);
        if (existing != null || !create) return existing;
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return generator.generateKey();
    }

    public static synchronized boolean restore(Context context) {
        try {
            byte[] data = file(context).readFully();
            if (data.length != 12 + 36 + 16) return false;
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.DECRYPT_MODE, key(false), new GCMParameterSpec(128, data, 0, 12));
            byte[] plain = cipher.doFinal(data, 12, data.length - 12);
            int id = ByteBuffer.wrap(plain).getInt();
            String hash = new String(plain, 4, 32, StandardCharsets.US_ASCII);
            if (id <= 0 || !hash.matches("[0-9a-f]{32}")) return false;
            BuildVars.APP_HASH = hash;
            BuildVars.APP_ID = id;
            return true;
        } catch (Exception unavailable) {
            return false;
        }
    }

    public static synchronized boolean save(Context context, int id, String hash) {
        if (id <= 0 || !hash.matches("[0-9a-f]{32}")) return false;
        AtomicFile target = file(context);
        FileOutputStream out = null;
        try {
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.ENCRYPT_MODE, key(true));
            byte[] iv = cipher.getIV();
            if (iv.length != 12) return false;
            byte[] plain = ByteBuffer.allocate(36).putInt(id).put(hash.getBytes(StandardCharsets.US_ASCII)).array();
            byte[] encrypted = cipher.doFinal(plain);
            out = target.startWrite();
            out.write(iv);
            out.write(encrypted);
            target.finishWrite(out);
            out = null;
            return restore(context) && BuildVars.APP_ID == id && hash.equals(BuildVars.APP_HASH);
        } catch (Exception unavailable) {
            if (out != null) target.failWrite(out);
            return false;
        }
    }
}
