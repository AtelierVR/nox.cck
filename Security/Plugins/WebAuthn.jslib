function noxPasskeyToBuffer(value) {
  if (!value) return null;
  var normalized = String(value)
    .replace(/-/g, '+')
    .replace(/_/g, '/');
  var padding = normalized.length % 4;
  if (padding > 0) 
    normalized += new Array(5 - padding).join('=');
  var binary = atob(normalized);
  var bytes = new Uint8Array(binary.length);
  for (var i = 0; i < binary.length; i++) 
    bytes[i] = binary.charCodeAt(i);
  return bytes.buffer;
}

function noxPasskeyToBase64Url(buffer) {
  if (!buffer) 
    return null;
  var bytes = new Uint8Array(buffer);
  var binary = '';
  for (var i = 0; i < bytes.length; i++) 
    binary += String.fromCharCode(bytes[i]);
  return btoa(binary)
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
}

function noxPasskeyDescriptions(list) {
  if (!list) 
    return undefined;
  var result = [];
  for (var i = 0; i < list.length; i++)
    result.push({ 
        type: list[i].type, 
        id: noxPasskeyToBuffer(list[i].id), 
        transports: list[i].transports 
    });
  return result;
}

function noxPasskeyResolve(id, payload) {
  SendMessage('NoxPasskey', 'Resolve', id + '|' + payload);
}

function noxPasskeyReject(id, message) {
  SendMessage('NoxPasskey', 'Reject', id + '|' + message);
}

function noxPasskeyCreationResponse(credential) {
  var response = credential.response;
  var answer = {
    id: credential.id,
    rawId: noxPasskeyToBase64Url(credential.rawId),
    type: credential.type,
    clientExtensionResults: credential.getClientExtensionResults(),
    response: {
      clientDataJSON: noxPasskeyToBase64Url(response.clientDataJSON),
      attestationObject: noxPasskeyToBase64Url(response.attestationObject)
    }
  };
  if (credential.authenticatorAttachment) 
    answer.authenticatorAttachment = credential.authenticatorAttachment;
  if (response.getTransports) 
    answer.response.transports = response.getTransports();
  if (response.getPublicKeyAlgorithm) 
    answer.response.publicKeyAlgorithm = response.getPublicKeyAlgorithm();
  if (response.getPublicKey) {
    var publicKey = response.getPublicKey();
    if (publicKey) 
        answer.response.publicKey = noxPasskeyToBase64Url(publicKey);
  }
  return answer;
}

function noxPasskeyAssertionResponse(credential) {
  var response = credential.response;
  var answer = {
    id: credential.id,
    rawId: noxPasskeyToBase64Url(credential.rawId),
    type: credential.type,
    clientExtensionResults: credential.getClientExtensionResults(),
    response: {
      clientDataJSON: noxPasskeyToBase64Url(response.clientDataJSON),
      authenticatorData: noxPasskeyToBase64Url(response.authenticatorData),
      signature: noxPasskeyToBase64Url(response.signature),
      userHandle: noxPasskeyToBase64Url(response.userHandle)
    }
  };
  if (credential.authenticatorAttachment) 
    answer.authenticatorAttachment = credential.authenticatorAttachment;
  return answer;
}

function noxPasskeyRun(id, create, raw) {
  if (!window.PublicKeyCredential || !navigator.credentials) {
    noxPasskeyReject(id, 'This browser does not support passkeys.');
    return;
  }

  var options;

  try {
    options = JSON.parse(raw);
  } catch (error) {
    noxPasskeyReject(id, 'The ceremony options could not be read.');
    return;
  }

  options.challenge = noxPasskeyToBuffer(options.challenge);

  if (options.user && options.user.id) 
    options.user.id = noxPasskeyToBuffer(options.user.id);

  options.allowCredentials = noxPasskeyDescriptions(options.allowCredentials);
  options.excludeCredentials = noxPasskeyDescriptions(options.excludeCredentials);

  var call = create
    ? navigator.credentials.create({ publicKey: options })
    : navigator.credentials.get({ publicKey: options });

  call.then(function (credential) {
    if (!credential) {
      noxPasskeyReject(id, 'The ceremony was cancelled.');
      return;
    }

    noxPasskeyResolve(id, JSON.stringify(create
      ? noxPasskeyCreationResponse(credential)
      : noxPasskeyAssertionResponse(credential)));
  }).catch(function (error) {
    noxPasskeyReject(id, (error && error.message) ? error.message : String(error));
  });
}

mergeInto(LibraryManager.library, {
  NoxPasskeyCreate: function (optionsPtr, id) {
    noxPasskeyRun(id, true, UTF8ToString(optionsPtr));
  },

  NoxPasskeyGet: function (optionsPtr, id) {
    noxPasskeyRun(id, false, UTF8ToString(optionsPtr));
  }
});
