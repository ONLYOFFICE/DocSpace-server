// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

package com.asc.authorization.application.configuration.authorization;

import com.asc.authorization.application.configuration.properties.SecurityConfigurationProperties;
import com.asc.authorization.application.security.filter.BasicSignatureAuthenticationFilter;
import com.asc.authorization.application.security.filter.RateLimiterFilter;
import com.asc.authorization.application.security.oauth.converter.FallbackScopeAuthorizationCodeRequestConverter;
import com.asc.authorization.application.security.oauth.converter.PersonalAccessTokenAuthenticationConverter;
import com.asc.authorization.application.security.oauth.converter.PublicClientRefreshTokenAuthenticationConverter;
import com.asc.authorization.application.security.oauth.generator.PrefixedAuthorizationCodeGenerator;
import com.asc.authorization.application.security.oauth.provider.PersonalAccessTokenAuthenticationProvider;
import com.asc.authorization.application.security.oauth.provider.PublicClientRefreshTokenAuthenticationProvider;
import com.asc.authorization.application.security.oauth.provider.TokenIntrospectionAuthenticationProvider;
import com.asc.authorization.application.security.provider.SignatureAuthenticationProvider;
import com.asc.authorization.application.security.service.SignatureService;
import jakarta.servlet.RequestDispatcher;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import lombok.RequiredArgsConstructor;
import lombok.SneakyThrows;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.beans.factory.annotation.Qualifier;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.boot.web.servlet.FilterRegistrationBean;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.core.Ordered;
import org.springframework.core.annotation.Order;
import org.springframework.core.env.Environment;
import org.springframework.http.HttpMethod;
import org.springframework.security.config.Customizer;
import org.springframework.security.config.annotation.web.builders.HttpSecurity;
import org.springframework.security.config.annotation.web.configurers.AbstractHttpConfigurer;
import org.springframework.security.config.annotation.web.configurers.oauth2.server.authorization.OAuth2AuthorizationServerConfigurer;
import org.springframework.security.crypto.password.NoOpPasswordEncoder;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.security.oauth2.core.oidc.OidcUserInfo;
import org.springframework.security.oauth2.server.authorization.OAuth2AuthorizationService;
import org.springframework.security.oauth2.server.authorization.authentication.OAuth2AuthorizationCodeRequestAuthenticationProvider;
import org.springframework.security.oauth2.server.authorization.authentication.OAuth2AuthorizationConsentAuthenticationProvider;
import org.springframework.security.oauth2.server.authorization.client.RegisteredClientRepository;
import org.springframework.security.oauth2.server.authorization.settings.AuthorizationServerSettings;
import org.springframework.security.oauth2.server.authorization.settings.ClientSettings;
import org.springframework.security.oauth2.server.resource.authentication.JwtAuthenticationToken;
import org.springframework.security.web.SecurityFilterChain;
import org.springframework.security.web.authentication.AuthenticationFailureHandler;
import org.springframework.security.web.authentication.AuthenticationSuccessHandler;
import org.springframework.security.web.authentication.logout.LogoutFilter;
import org.springframework.security.web.csrf.CsrfFilter;
import org.springframework.security.web.servlet.util.matcher.PathPatternRequestMatcher;
import org.springframework.web.cors.CorsConfiguration;
import org.springframework.web.cors.CorsConfigurationSource;
import org.springframework.web.cors.UrlBasedCorsConfigurationSource;

/**
 * Configuration class for setting up the OAuth2 Authorization Server.
 *
 * <p>This configuration class handles the security settings, endpoint configurations, and various
 * authentication-related components for the OAuth2 Authorization Server.
 */
@Configuration
@RequiredArgsConstructor
public class AuthorizationServerConfiguration {
  @Value("${spring.application.region}")
  private String region;

  @Autowired private Environment environment;

  private static final String CLIENT_SECRET_BASIC = "client_secret_basic";
  private static final String CLIENT_SECRET_POST = "client_secret_post";
  private static final String NONE = "none";

  private static final String AUTHORIZATION_CODE = "authorization_code";
  private static final String PERSONAL_ACCESS_TOKEN = "personal_access_token";
  private static final String REFRESH_TOKEN = "refresh_token";

  private final AuthorizationFormConfiguration formConfiguration;

  private final Optional<RateLimiterFilter> rateLimiterFilter;
  private final BasicSignatureAuthenticationFilter authenticationFilter;

  private final PersonalAccessTokenAuthenticationProvider personalAccessTokenAuthenticationProvider;
  private final SignatureAuthenticationProvider codeAuthenticationProvider;
  private final TokenIntrospectionAuthenticationProvider tokenIntrospectionAuthenticationProvider;

  private final AuthenticationSuccessHandler authenticationSuccessHandler;
  private final AuthenticationFailureHandler authenticationFailureHandler;

  /**
   * Configures a dedicated security filter chain for actuator health endpoints.
   *
   * @param http the HttpSecurity object for configuring security
   * @return the SecurityFilterChain object representing the configured security filter chain
   * @throws Exception if an error occurs during configuration
   */
  @Order(0)
  @Bean("authorizationHealthProbeSecurityFilterChain")
  SecurityFilterChain authorizationHealthProbeSecurityFilterChain(HttpSecurity http)
      throws Exception {
    return http.securityMatcher("/health", "/health/**")
        .authorizeHttpRequests(authorizeRequests -> authorizeRequests.anyRequest().permitAll())
        .csrf(AbstractHttpConfigurer::disable)
        .cors(AbstractHttpConfigurer::disable)
        .build();
  }

  /**
   * Configures the security filter chain for the authorization server.
   *
   * <p>This method sets up the endpoint-specific security rules, authentication providers, filters,
   * and exception handling for the OAuth2 Authorization Server.
   *
   * @param http the {@link HttpSecurity} object used to configure security settings.
   * @return the constructed {@link SecurityFilterChain}.
   */
  @Bean
  @Order(Ordered.HIGHEST_PRECEDENCE)
  @SneakyThrows
  public SecurityFilterChain authorizationServerSecurityFilterChain(
      HttpSecurity http,
      SecurityConfigurationProperties securityConfigurationProperties,
      RegisteredClientRepository registeredClientRepository,
      OAuth2AuthorizationService authorizationService,
      SignatureService signatureService) {
    var fallbackScopeAuthorizationCodeRequestConverter =
        new FallbackScopeAuthorizationCodeRequestConverter(registeredClientRepository);
    var personalAccessTokenAuthenticationConverter =
        new PersonalAccessTokenAuthenticationConverter(
            securityConfigurationProperties, signatureService);
    var prefixedCodeGenerator = new PrefixedAuthorizationCodeGenerator(environment, region);
    var authorizationServerConfigurer = new OAuth2AuthorizationServerConfigurer();
    var endpointsMatcher = authorizationServerConfigurer.getEndpointsMatcher();
    var supportedScopes =
        List.of(
            "accounts:read", "accounts:write",
            "rooms:read", "rooms:write",
            "accounts.self:read", "accounts.self:write",
            "files:read", "files:write",
            "ai:read", "ai:write");

    http.securityMatcher(endpointsMatcher)
        .authorizeHttpRequests(
            authorize -> {
              authorize.requestMatchers("/oauth2/introspect").permitAll();
              authorize.anyRequest().authenticated();
            })
        .oauth2ResourceServer(oauth2 -> oauth2.jwt(Customizer.withDefaults()))
        .csrf(csrf -> csrf.ignoringRequestMatchers(endpointsMatcher))
        .apply(authorizationServerConfigurer);

    http.getConfigurer(OAuth2AuthorizationServerConfigurer.class)
        .authorizationServerMetadataEndpoint(
            authorizationMetadataEndpoint ->
                authorizationMetadataEndpoint.authorizationServerMetadataCustomizer(
                    metadataConfigurer ->
                        metadataConfigurer
                            .grantTypes(
                                types -> {
                                  types.retainAll(List.of(AUTHORIZATION_CODE, REFRESH_TOKEN));
                                  types.add(PERSONAL_ACCESS_TOKEN);
                                })
                            .scopes(scopes -> scopes.addAll(supportedScopes))
                            .tokenEndpointAuthenticationMethods(
                                methods -> {
                                  methods.clear();
                                  methods.add(CLIENT_SECRET_POST);
                                  methods.add(NONE);
                                })
                            .tokenIntrospectionEndpointAuthenticationMethods(
                                methods -> {
                                  methods.clear();
                                  methods.add(CLIENT_SECRET_POST);
                                })
                            .tokenRevocationEndpointAuthenticationMethods(
                                methods -> {
                                  methods.clear();
                                  methods.add(CLIENT_SECRET_POST);
                                  methods.add(NONE);
                                })))
        .oidc(
            oidcConfigurer ->
                oidcConfigurer
                    .providerConfigurationEndpoint(
                        providerConfigurationEndpoint ->
                            providerConfigurationEndpoint.providerConfigurationCustomizer(
                                builder ->
                                    builder
                                        .grantTypes(
                                            types -> {
                                              types.retainAll(
                                                  List.of(AUTHORIZATION_CODE, REFRESH_TOKEN));
                                              types.add(PERSONAL_ACCESS_TOKEN);
                                            })
                                        .scopes(scopes -> scopes.addAll(supportedScopes))
                                        .tokenEndpointAuthenticationMethods(
                                            methods -> {
                                              methods.clear();
                                              methods.add(CLIENT_SECRET_POST);
                                              methods.add(NONE);
                                            })
                                        .tokenIntrospectionEndpointAuthenticationMethods(
                                            methods -> {
                                              methods.clear();
                                              methods.add(CLIENT_SECRET_POST);
                                            })
                                        .tokenRevocationEndpointAuthenticationMethods(
                                            methods -> {
                                              methods.clear();
                                              methods.add(CLIENT_SECRET_POST);
                                              methods.add(NONE);
                                            })
                                        .build()))
                    .userInfoEndpoint(
                        uinfoConfigurer ->
                            uinfoConfigurer.userInfoMapper(
                                (context) -> {
                                  var authentication = context.getAuthentication();
                                  var principal = authentication.getPrincipal();
                                  if (principal instanceof JwtAuthenticationToken jwtPrincipal)
                                    return new OidcUserInfo(jwtPrincipal.getToken().getClaims());
                                  return new OidcUserInfo(Map.of("sub", authentication.getName()));
                                })))
        .clientAuthentication(
            c ->
                c.authenticationConverter(
                        new PublicClientRefreshTokenAuthenticationConverter(
                            PathPatternRequestMatcher.withDefaults()
                                .matcher(
                                    HttpMethod.POST,
                                    authorizationServerSettings().getTokenRevocationEndpoint())))
                    .authenticationProvider(
                        new PublicClientRefreshTokenAuthenticationProvider(
                            registeredClientRepository, authorizationService)))
        .tokenEndpoint(
            t ->
                t.accessTokenRequestConverters(
                        converters -> converters.add(personalAccessTokenAuthenticationConverter))
                    .authenticationProviders(
                        providers -> providers.add(personalAccessTokenAuthenticationProvider)))
        .authorizationEndpoint(
            e -> {
              e.consentPage(formConfiguration.getConsent());
              e.authorizationRequestConverter(fallbackScopeAuthorizationCodeRequestConverter);
              e.authenticationProvider(codeAuthenticationProvider);
              e.authenticationProviders(
                  providers -> {
                    for (var provider : providers) {
                      if (provider
                          instanceof
                          OAuth2AuthorizationCodeRequestAuthenticationProvider codeProvider)
                        codeProvider.setAuthorizationCodeGenerator(prefixedCodeGenerator);
                      if (provider
                          instanceof
                          OAuth2AuthorizationConsentAuthenticationProvider consentProvider)
                        consentProvider.setAuthorizationCodeGenerator(prefixedCodeGenerator);
                    }
                  });
              e.authorizationResponseHandler(authenticationSuccessHandler);
              e.errorResponseHandler(authenticationFailureHandler);
            })
        .tokenIntrospectionEndpoint(
            i -> i.authenticationProvider(tokenIntrospectionAuthenticationProvider));

    http.exceptionHandling(
        e ->
            e.defaultAuthenticationEntryPointFor(
                (request, response, authException) -> {
                  RequestDispatcher dispatcher =
                      request.getRequestDispatcher(formConfiguration.getLogin());
                  dispatcher.forward(request, response);
                },
                PathPatternRequestMatcher.withDefaults().matcher(formConfiguration.getLogin())));
    rateLimiterFilter.ifPresent(filter -> http.addFilterBefore(filter, CsrfFilter.class));
    http.addFilterBefore(authenticationFilter, LogoutFilter.class);

    http.cors(c -> c.configurationSource(corsConfigurationSource()));
    http.csrf(AbstractHttpConfigurer::disable);

    return http.build();
  }

  /**
   * Both {@code authenticationFilter} and {@code rateLimiterFilter} are {@code @Component}s, so
   * Spring Boot auto-registers them as raw servlet filters on {@code /*} in addition to their
   * explicit wiring into {@link HttpSecurity} above. That auto-registration bypasses {@code
   * securityMatcher} scoping entirely - e.g. requests to {@code /health/readiness} still run
   * through {@code rateLimiterFilter}, which then depends on Redis being reachable. Disabling the
   * auto-registration keeps each filter active only where it's explicitly added via {@code
   * addFilterBefore}.
   */
  @Bean("authorizationDisableBasicSignatureAuthFilterAutoRegistration")
  FilterRegistrationBean<BasicSignatureAuthenticationFilter>
      disableBasicSignatureAuthFilterAutoRegistration() {
    var registration = new FilterRegistrationBean<>(authenticationFilter);
    registration.setEnabled(false);
    return registration;
  }

  @Bean("authorizationDisableRateLimiterFilterAutoRegistration")
  @ConditionalOnProperty(prefix = "bucket4j", name = "enabled", havingValue = "true")
  FilterRegistrationBean<RateLimiterFilter> disableRateLimiterFilterAutoRegistration(
      @Qualifier("authorizationRateLimiterFilter") RateLimiterFilter filter) {
    var registration = new FilterRegistrationBean<>(filter);
    registration.setEnabled(false);
    return registration;
  }

  /**
   * Creates and configures a CORS (Cross-Origin Resource Sharing) configuration source. This
   * configuration should be acceptable since we fully rely on signatures
   *
   * <p>This method sets up a permissive CORS configuration that allows:
   *
   * <ul>
   *   <li>All origins ({@code "*"}) to access the endpoints
   *   <li>All HTTP methods ({@code "*"}) including GET, POST, PUT, DELETE, etc.
   *   <li>All headers ({@code "*"}) in cross-origin requests
   *   <li>Preflight request caching for 1 hour (3600 seconds)
   * </ul>
   *
   * <p>The configuration is applied to all URL patterns ({@code "/**"}) within the application.
   *
   * @return a {@link CorsConfigurationSource} that provides CORS configuration for all endpoints
   * @see CorsConfiguration
   * @see UrlBasedCorsConfigurationSource
   */
  CorsConfigurationSource corsConfigurationSource() {
    var configuration = new CorsConfiguration();
    configuration.setAllowedOrigins(List.of("*"));
    configuration.setAllowedMethods(List.of("*"));
    configuration.setAllowedHeaders(List.of("*"));
    configuration.setMaxAge(3600L);

    var source = new UrlBasedCorsConfigurationSource();
    source.registerCorsConfiguration("/**", configuration);
    return source;
  }

  /**
   * Configures the settings for the OAuth2 Authorization Server endpoints.
   *
   * <p>This method defines the URI paths for all OAuth2 protocol endpoints including authorization,
   * token issuance, introspection, revocation, JWK set, and OpenID Connect specific endpoints.
   * These settings determine how clients interact with the authorization server.
   *
   * @return the configured {@link AuthorizationServerSettings} bean with customized endpoint paths.
   */
  @Bean
  public AuthorizationServerSettings authorizationServerSettings() {
    return AuthorizationServerSettings.builder()
        .authorizationEndpoint("/oauth2/authorize")
        .tokenEndpoint("/oauth2/token")
        .tokenIntrospectionEndpoint("/oauth2/introspect")
        .tokenRevocationEndpoint("/oauth2/revoke")
        .jwkSetEndpoint("/oauth2/jwks")
        .oidcUserInfoEndpoint("/oauth2/userinfo")
        .build();
  }

  /**
   * Configures client settings for the OAuth2 Authorization Server.
   *
   * <p>The client settings determine whether authorization consent and proof keys are required for
   * client interactions.
   *
   * @return the configured {@link ClientSettings} bean.
   */
  @Bean
  public ClientSettings clientSettings() {
    return ClientSettings.builder()
        .requireAuthorizationConsent(true)
        .requireProofKey(false)
        .build();
  }

  /**
   * Configures the password encoder.
   *
   * <p>In this implementation, a NoOpPasswordEncoder is used, which does not apply any encoding.
   * Since we rely on x-signature instead of users, we do not really need an encoder.
   *
   * @return the {@link PasswordEncoder} bean.
   */
  @Bean
  public PasswordEncoder passwordEncoder() {
    return NoOpPasswordEncoder.getInstance();
  }
}
