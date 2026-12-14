package org.telegram.ui;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.text.InputType;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import org.telegram.messenger.ApplicationLoader;
import org.telegram.messenger.zephyr.ZephyrApiCredentials;
import java.util.Locale;

public final class ZephyrApiSetupActivity extends Activity {
    private LinearLayout form;
    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    private TextView text(String value, int size, int color, int top) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(color);
        view.setPadding(0, dp(top), 0, dp(6));
        form.addView(view);
        return view;
    }

    private EditText field(String name, int type) {
        TextView label = text(name, 14, 0xff244057, 16);
        EditText input = new EditText(this);
        input.setId(View.generateViewId());
        label.setLabelFor(input.getId());
        input.setInputType(type);
        input.setSingleLine();
        input.setSaveEnabled(false);
        input.setMinHeight(dp(52));
        input.setTextColor(0xff112d42);
        form.addView(input);
        return input;
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        getWindow().setStatusBarColor(0xff164967);
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(0xfff6faff);
        form = new LinearLayout(this);
        form.setOrientation(LinearLayout.VERTICAL);
        form.setPadding(dp(26), dp(44), dp(26), dp(60));
        if (android.os.Build.VERSION.SDK_INT >= 26) {
            form.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        }
        scroll.addView(form);
        setContentView(scroll);
        boolean ru = !"en".equals(Locale.getDefault().getLanguage());
        text("ZephyrGram", 19, 0xff096ca5, 0).setTypeface(Typeface.DEFAULT_BOLD);
        text(ru ? "Настройка Telegram API" : "Set up Telegram API", 27, 0xff112d42, 18)
                .setTypeface(Typeface.DEFAULT_BOLD);
        text(ru ? "Откройте API development tools и скопируйте данные своего приложения. Они хранятся на этом устройстве в зашифрованном виде."
                : "Open API development tools and copy your own app credentials. They are stored encrypted on this device.", 16, 0xff425b70, 8);
        TextView link = text("my.telegram.org/apps ↗", 17, 0xff006da7, 12);
        link.setMinHeight(dp(48));
        link.setOnClickListener(v -> {
            try {
                startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://my.telegram.org/apps")));
            } catch (android.content.ActivityNotFoundException e) {
                link.setTextIsSelectable(true);
            }
        });
        EditText id = field("API ID", InputType.TYPE_CLASS_NUMBER);
        EditText hash = field("API Hash", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        TextView error = text("", 15, 0xffa71827, 8);
        Button submit = new Button(this);
        submit.setText(ru ? "Перейти ко входу" : "Continue to sign in");
        submit.setAllCaps(false);
        submit.setTextColor(0xffffffff);
        submit.setMinHeight(dp(52));
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(0xff086da4);
        bg.setCornerRadius(dp(14));
        submit.setBackground(bg);
        form.addView(submit);
        submit.setOnClickListener(v -> {
            int apiId;
            try {
                apiId = Integer.parseInt(id.getText().toString().trim());
                if (apiId <= 0) throw new NumberFormatException();
            } catch (NumberFormatException e) {
                id.setError(ru ? "Введите положительное целое число" : "Enter a positive integer");
                id.requestFocus();
                return;
            }
            String apiHash = hash.getText().toString().trim().toLowerCase(Locale.ROOT);
            if (!apiHash.matches("[0-9a-f]{32}")) {
                hash.setError(ru ? "Нужно 32 символа от 0 до 9 и от a до f" : "Enter 32 hexadecimal characters");
                hash.requestFocus();
                return;
            }
            if (!ZephyrApiCredentials.save(this, apiId, apiHash)) {
                error.setText(ru ? "Не удалось сохранить данные. Разблокируйте устройство и повторите попытку."
                        : "Could not save credentials. Unlock the device and try again.");
                return;
            }
            submit.setEnabled(false);
            hash.setText("");
            ApplicationLoader.startZephyrServices();
            startActivity(new Intent(this, LaunchActivity.class).setAction(Intent.ACTION_MAIN));
            finish();
        });
    }
}
